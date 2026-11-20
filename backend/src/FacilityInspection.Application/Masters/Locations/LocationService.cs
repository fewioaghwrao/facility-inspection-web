using System.Linq.Expressions;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Locations;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Masters.Locations;

public sealed class LocationService(IAppDbContext db, IClock clock, ICurrentUser currentUser, IAuditWriter audit)
{
    private static readonly Dictionary<string, Func<IQueryable<Row>, IOrderedQueryable<Row>>> Sorts = new()
    {
        ["code"] = q => q.OrderBy(x => x.Site.Code).ThenBy(x => x.Location.Code),
        ["name"] = q => q.OrderBy(x => x.Location.Name).ThenBy(x => x.Location.Code),
        ["updatedDesc"] = q => q.OrderByDescending(x => x.Location.UpdatedAtUtc ?? x.Location.CreatedAtUtc).ThenBy(x => x.Location.Code),
    };

    private static readonly Expression<Func<Row, LocationDto>> ToDto = x => new LocationDto(
        x.Location.Id,
        x.Location.FactorySiteId,
        x.Site.Code,
        x.Site.Name,
        x.Location.Code,
        x.Location.Name,
        x.Location.Floor,
        x.Location.Description,
        x.Location.IsActive,
        x.Location.CreatedAtUtc,
        x.Location.UpdatedAtUtc);

    public async Task<PagedResult<LocationDto>> SearchAsync(LocationQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(Sorts.Keys.ToHashSet(), "code");

        var q = Rows();
        if (query.FactorySiteId is { } siteId)
        {
            q = q.Where(x => x.Location.FactorySiteId == siteId);
        }

        if (!query.IncludeInactive)
        {
            q = q.Where(x => x.Location.IsActive);
        }

        if (Text.Keyword(query.Q) is { } kw)
        {
            var upper = kw.ToUpperInvariant();
            q = q.Where(x => x.Location.Code.Contains(upper) || x.Location.Name.Contains(kw));
        }

        return await q.ApplySort(page.Sort!, Sorts).Select(ToDto).ToPagedResultAsync(page, ct);
    }

    public async Task<LocationDto> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureManager();
        return await Rows().Where(x => x.Location.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("設置場所");
    }

    public async Task<LocationDto> CreateAsync(CreateLocationRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var site = await db.FactorySites.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.FactorySiteId, ct)
            ?? throw new RequestValidationException("工場が存在しません。", Field("factorySiteId", "工場が存在しません。"));
        if (!site.IsActive)
        {
            throw new ConflictException(MasterErrorCodes.InactiveReference, "無効な工場には設置場所を追加できません。");
        }

        var code = Text.NormalizeCode(request.Code);
        if (await db.Locations.AnyAsync(x => x.FactorySiteId == site.Id && x.Code == code, ct))
        {
            throw new ConflictException(MasterErrorCodes.LocationCodeExists, $"場所コード {code} はこの工場に既に登録されています。");
        }

        var location = new Location(Guid.CreateVersion7(), site.Id, request.Code, request.Name, request.Floor, request.Description, clock.UtcNow);
        db.Locations.Add(location);
        audit.Add(AuditActionType.Create, AuditEntityType.Location, location.Id, after: Snapshot(location));
        await db.SaveChangesAsync(ct);
        return await GetAsync(location.Id, ct);
    }

    public async Task<LocationDto> UpdateAsync(Guid id, UpdateLocationRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var location = await FindAsync(id, ct);
        var before = Snapshot(location);
        location.Update(request.Name, request.Floor, request.Description, clock.UtcNow);
        audit.Add(AuditActionType.Update, AuditEntityType.Location, location.Id, before, Snapshot(location));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<LocationDto> SetActiveAsync(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var location = await FindAsync(id, ct);
        if (location.IsActive != request.IsActive)
        {
            var before = Snapshot(location);
            location.SetActive(request.IsActive, clock.UtcNow);
            audit.Add(AuditActionType.Update, AuditEntityType.Location, location.Id, before, Snapshot(location));
            await db.SaveChangesAsync(ct);
        }

        return await GetAsync(id, ct);
    }

    // 絞り込み・並べ替えは DTO 化の前に行う（コンストラクター射影の後ろは SQL に変換できないため）
    private IQueryable<Row> Rows()
        => from l in db.Locations.AsNoTracking()
           join s in db.FactorySites.AsNoTracking() on l.FactorySiteId equals s.Id
           select new Row { Location = l, Site = s };

    private async Task<Location> FindAsync(Guid id, CancellationToken ct)
        => await db.Locations.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("設置場所");

    private static object Snapshot(Location l) => new { l.FactorySiteId, l.Code, l.Name, l.Floor, l.Description, l.IsActive };

    private sealed class Row
    {
        public required Location Location { get; init; }

        public required Domain.Sites.FactorySite Site { get; init; }
    }

    private static Dictionary<string, string[]> Field(string name, string message) => new() { [name] = [message] };
}
