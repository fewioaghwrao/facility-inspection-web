using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Sites;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Masters.FactorySites;

public sealed class FactorySiteService(IAppDbContext db, IClock clock, ICurrentUser currentUser, IAuditWriter audit)
{
    private static readonly Dictionary<string, Func<IQueryable<FactorySite>, IOrderedQueryable<FactorySite>>> Sorts = new()
    {
        ["code"] = q => q.OrderBy(x => x.Code),
        ["name"] = q => q.OrderBy(x => x.Name).ThenBy(x => x.Code),
        ["updatedDesc"] = q => q.OrderByDescending(x => x.UpdatedAtUtc ?? x.CreatedAtUtc).ThenBy(x => x.Code),
    };

    public async Task<PagedResult<FactorySiteDto>> SearchAsync(FactorySiteQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(Sorts.Keys.ToHashSet(), "code");

        var q = db.FactorySites.AsNoTracking();
        if (!query.IncludeInactive)
        {
            q = q.Where(x => x.IsActive);
        }

        if (Text.Keyword(query.Q) is { } kw)
        {
            var upper = kw.ToUpperInvariant();
            q = q.Where(x => x.Code.Contains(upper) || x.Name.Contains(kw));
        }

        return await q.ApplySort(page.Sort!, Sorts).Select(ToDto).ToPagedResultAsync(page, ct);
    }

    public async Task<FactorySiteDto> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureManager();
        return await db.FactorySites.AsNoTracking().Where(x => x.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("工場");
    }

    public async Task<FactorySiteDto> CreateAsync(CreateFactorySiteRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var code = Text.NormalizeCode(request.Code);
        if (await db.FactorySites.AnyAsync(x => x.Code == code, ct))
        {
            throw new ConflictException(MasterErrorCodes.FactorySiteCodeExists, $"工場コード {code} は既に登録されています。");
        }

        var site = new FactorySite(Guid.CreateVersion7(), request.Code, request.Name, request.Description, clock.UtcNow);
        db.FactorySites.Add(site);
        audit.Add(AuditActionType.Create, AuditEntityType.FactorySite, site.Id, after: Snapshot(site));
        await db.SaveChangesAsync(ct);
        return ToDtoFunc(site);
    }

    public async Task<FactorySiteDto> UpdateAsync(Guid id, UpdateFactorySiteRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var site = await FindAsync(id, ct);
        var before = Snapshot(site);
        site.Update(request.Name, request.Description, clock.UtcNow);
        audit.Add(AuditActionType.Update, AuditEntityType.FactorySite, site.Id, before, Snapshot(site));
        await db.SaveChangesAsync(ct);
        return ToDtoFunc(site);
    }

    public async Task<FactorySiteDto> SetActiveAsync(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var site = await FindAsync(id, ct);
        if (site.IsActive != request.IsActive)
        {
            var before = Snapshot(site);
            site.SetActive(request.IsActive, clock.UtcNow);
            audit.Add(AuditActionType.Update, AuditEntityType.FactorySite, site.Id, before, Snapshot(site));
            await db.SaveChangesAsync(ct);
        }

        return ToDtoFunc(site);
    }

    private async Task<FactorySite> FindAsync(Guid id, CancellationToken ct)
        => await db.FactorySites.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("工場");

    private static object Snapshot(FactorySite s) => new { s.Code, s.Name, s.Description, s.IsActive };

    private static readonly System.Linq.Expressions.Expression<Func<FactorySite, FactorySiteDto>> ToDto =
        x => new FactorySiteDto(x.Id, x.Code, x.Name, x.Description, x.IsActive, x.CreatedAtUtc, x.UpdatedAtUtc);

    private static readonly Func<FactorySite, FactorySiteDto> ToDtoFunc = ToDto.Compile();
}
