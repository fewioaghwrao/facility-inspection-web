using System.Linq.Expressions;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Sites;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Masters.Equipments;

public sealed class EquipmentService(IAppDbContext db, IClock clock, ICurrentUser currentUser, IAuditWriter audit)
{
    private static readonly Dictionary<string, Func<IQueryable<Row>, IOrderedQueryable<Row>>> Sorts = new()
    {
        ["code"] = q => q.OrderBy(x => x.Equipment.EquipmentCode),
        ["name"] = q => q.OrderBy(x => x.Equipment.Name).ThenBy(x => x.Equipment.EquipmentCode),
        ["location"] = q => q.OrderBy(x => x.Site.Code).ThenBy(x => x.Location.Code).ThenBy(x => x.Equipment.EquipmentCode),
        ["updatedDesc"] = q => q.OrderByDescending(x => x.Equipment.UpdatedAtUtc ?? x.Equipment.CreatedAtUtc).ThenBy(x => x.Equipment.EquipmentCode),
    };

    private static readonly Expression<Func<Row, EquipmentDto>> ToDto = x => new EquipmentDto(
        x.Equipment.Id,
        x.Location.Id,
        x.Location.Code,
        x.Location.Name,
        x.Site.Id,
        x.Site.Code,
        x.Site.Name,
        x.Equipment.EquipmentCode,
        x.Equipment.Name,
        x.Equipment.EquipmentType,
        x.Equipment.Manufacturer,
        x.Equipment.ModelNumber,
        x.Equipment.SerialNumber,
        x.Equipment.InstalledOn,
        x.Equipment.Status,
        x.Equipment.Notes,
        x.Equipment.CreatedAtUtc,
        x.Equipment.UpdatedAtUtc);

    public async Task<PagedResult<EquipmentDto>> SearchAsync(EquipmentQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(Sorts.Keys.ToHashSet(), "code");

        var q = Rows();
        if (query.FactorySiteId is { } siteId)
        {
            q = q.Where(x => x.Site.Id == siteId);
        }

        if (query.LocationId is { } locationId)
        {
            q = q.Where(x => x.Location.Id == locationId);
        }

        if (query.EquipmentType is { } type)
        {
            q = q.Where(x => x.Equipment.EquipmentType == type);
        }

        if (query.Status is { } status)
        {
            q = q.Where(x => x.Equipment.Status == status);
        }

        if (Text.Keyword(query.Q) is { } kw)
        {
            var upper = kw.ToUpperInvariant();
            q = q.Where(x => x.Equipment.EquipmentCode.Contains(upper) || x.Equipment.Name.Contains(kw));
        }

        return await q.ApplySort(page.Sort!, Sorts).Select(ToDto).ToPagedResultAsync(page, ct);
    }

    public async Task<EquipmentDto> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureManager();
        return await Rows().Where(x => x.Equipment.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("設備");
    }

    public async Task<EquipmentDto> CreateAsync(CreateEquipmentRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        await EnsureLocationUsableAsync(request.LocationId, ct);

        var code = Text.NormalizeCode(request.EquipmentCode);
        if (await db.Equipments.AnyAsync(x => x.EquipmentCode == code, ct))
        {
            throw new ConflictException(MasterErrorCodes.EquipmentCodeExists, $"設備コード {code} は既に登録されています。");
        }

        var equipment = new Equipment(
            Guid.CreateVersion7(),
            request.LocationId,
            request.EquipmentCode,
            request.Name,
            request.EquipmentType,
            clock.UtcNow,
            request.Manufacturer,
            request.ModelNumber,
            request.SerialNumber,
            request.InstalledOn,
            request.Notes);
        db.Equipments.Add(equipment);
        audit.Add(AuditActionType.Create, AuditEntityType.Equipment, equipment.Id, after: Snapshot(equipment));
        await db.SaveChangesAsync(ct);
        return await GetAsync(equipment.Id, ct);
    }

    public async Task<EquipmentDto> UpdateAsync(Guid id, UpdateEquipmentRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var equipment = await db.Equipments.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("設備");
        if (equipment.LocationId != request.LocationId)
        {
            await EnsureLocationUsableAsync(request.LocationId, ct);
        }

        var before = Snapshot(equipment);
        var now = clock.UtcNow;
        equipment.UpdateDetails(
            request.LocationId,
            request.Name,
            request.Manufacturer,
            request.ModelNumber,
            request.SerialNumber,
            request.InstalledOn,
            request.Notes,
            now);
        equipment.ChangeStatus(request.Status, now);
        audit.Add(AuditActionType.Update, AuditEntityType.Equipment, equipment.Id, before, Snapshot(equipment));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>設置先の場所と工場がともに存在し有効であること（詳細設計書 4.5）。</summary>
    private async Task EnsureLocationUsableAsync(Guid locationId, CancellationToken ct)
    {
        var target = await (
            from l in db.Locations.AsNoTracking()
            join s in db.FactorySites.AsNoTracking() on l.FactorySiteId equals s.Id
            where l.Id == locationId
            select new { LocationActive = l.IsActive, SiteActive = s.IsActive }).SingleOrDefaultAsync(ct);

        if (target is null)
        {
            throw new RequestValidationException(
                "設置場所が存在しません。",
                new Dictionary<string, string[]> { ["locationId"] = ["設置場所が存在しません。"] });
        }

        if (!target.LocationActive || !target.SiteActive)
        {
            throw new ConflictException(MasterErrorCodes.InactiveReference, "無効な設置場所・工場には設備を配置できません。");
        }
    }

    private IQueryable<Row> Rows()
        => from e in db.Equipments.AsNoTracking()
           join l in db.Locations.AsNoTracking() on e.LocationId equals l.Id
           join s in db.FactorySites.AsNoTracking() on l.FactorySiteId equals s.Id
           select new Row { Equipment = e, Location = l, Site = s };

    private static object Snapshot(Equipment e) => new
    {
        e.LocationId,
        e.EquipmentCode,
        e.Name,
        e.EquipmentType,
        e.Manufacturer,
        e.ModelNumber,
        e.SerialNumber,
        e.InstalledOn,
        e.Status,
        e.Notes,
    };

    private sealed class Row
    {
        public required Equipment Equipment { get; init; }

        public required Location Location { get; init; }

        public required FactorySite Site { get; init; }
    }
}
