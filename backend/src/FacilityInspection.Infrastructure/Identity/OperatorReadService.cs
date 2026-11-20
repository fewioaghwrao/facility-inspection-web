using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Infrastructure.Identity;

public sealed class OperatorReadService(InspectionDbContext db, IClock clock) : IOperatorReadService
{
    public async Task<PagedResult<OperatorDto>> SearchAsync(OperatorQuery query, PageRequest page, CancellationToken cancellationToken = default)
    {
        var q = Rows();
        if (!query.IncludeInactive)
        {
            q = q.Where(x => x.IsActive);
        }

        if (query.Role is { } role)
        {
            var roleName = role.ToString();
            q = q.Where(x => x.RoleName == roleName);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var kw = query.Q.Trim();
            var upper = kw.ToUpperInvariant();
            q = q.Where(x => x.NormalizedLoginId!.Contains(upper) || x.DisplayName.Contains(kw));
        }

        q = page.Sort switch
        {
            "displayName" => q.OrderBy(x => x.DisplayName).ThenBy(x => x.LoginId),
            "lastLoginDesc" => q.OrderByDescending(x => x.LastLoginAtUtc).ThenBy(x => x.LoginId),
            _ => q.OrderBy(x => x.LoginId),
        };

        var total = await q.CountAsync(cancellationToken);
        var rows = await q.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<OperatorDto>(rows.Select(ToDto).ToList(), page.Page, page.PageSize, total, page.Sort!);
    }

    public async Task<OperatorDto?> GetAsync(Guid operatorId, CancellationToken cancellationToken = default)
    {
        var row = await Rows().Where(x => x.Id == operatorId).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : ToDto(row);
    }

    public Task<int> CountActiveInRoleAsync(string roleName, Guid? excludingOperatorId, CancellationToken cancellationToken = default)
        => Rows().CountAsync(
            x => x.IsActive && x.RoleName == roleName && (excludingOperatorId == null || x.Id != excludingOperatorId),
            cancellationToken);

    private IQueryable<Row> Rows()
        => from o in db.Operators.AsNoTracking()
           join u in db.Users.AsNoTracking() on o.AuthUserId equals u.Id
           select new Row
           {
               Id = o.Id,
               LoginId = u.UserName!,
               NormalizedLoginId = u.NormalizedUserName,
               DisplayName = o.DisplayName,
               IsActive = o.IsActive,
               LockoutEnd = u.LockoutEnd,
               LastLoginAtUtc = o.LastLoginAtUtc,
               CreatedAtUtc = o.CreatedAtUtc,
               UpdatedAtUtc = o.UpdatedAtUtc,
               // 1ユーザー1ロールで運用する（複数あれば名前順の先頭）
               RoleName = (from ur in db.UserRoles
                           join r in db.Roles on ur.RoleId equals r.Id
                           where ur.UserId == u.Id
                           orderby r.Name
                           select r.Name).FirstOrDefault(),
           };

    private OperatorDto ToDto(Row x) => new(
        x.Id,
        x.LoginId,
        x.DisplayName,
        RoleNames.ToRole(x.RoleName),
        x.IsActive,
        x.LockoutEnd is { } end && end > clock.UtcNow,
        x.LastLoginAtUtc,
        x.CreatedAtUtc,
        x.UpdatedAtUtc);

    private sealed class Row
    {
        public Guid Id { get; init; }

        public string LoginId { get; init; } = string.Empty;

        public string? NormalizedLoginId { get; init; }

        public string DisplayName { get; init; } = string.Empty;

        public bool IsActive { get; init; }

        public DateTimeOffset? LockoutEnd { get; init; }

        public DateTimeOffset? LastLoginAtUtc { get; init; }

        public DateTimeOffset CreatedAtUtc { get; init; }

        public DateTimeOffset? UpdatedAtUtc { get; init; }

        public string? RoleName { get; init; }
    }
}
