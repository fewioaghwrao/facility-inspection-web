using System.Linq.Expressions;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Inspections;

/// <summary>
/// 点検の照会（詳細・担当点検一覧・未実施・承認待ち・異常：詳細設計書 6.7）。
/// Manager は全件、Inspector は自分に割り当てられた予定の点検のみ。担当外は 404。
/// </summary>
public sealed class InspectionQueryService(IAppDbContext db, ICurrentUser currentUser)
{
    private static readonly Dictionary<string, Func<IQueryable<Row>, IOrderedQueryable<Row>>> ListSorts = new()
    {
        ["dateDesc"] = q => q.OrderByDescending(x => x.Schedule.ScheduledDate).ThenBy(x => x.Equipment.EquipmentCode),
        ["dateAsc"] = q => q.OrderBy(x => x.Schedule.ScheduledDate).ThenBy(x => x.Equipment.EquipmentCode),
        ["completedAsc"] = q => q.OrderBy(x => x.Inspection!.CompletedAtUtc).ThenBy(x => x.Schedule.ScheduledDate),
        ["equipment"] = q => q.OrderBy(x => x.Equipment.EquipmentCode).ThenByDescending(x => x.Schedule.ScheduledDate),
    };

    private static readonly Dictionary<string, Func<IQueryable<AbnormalRow>, IOrderedQueryable<AbnormalRow>>> AbnormalSorts = new()
    {
        ["dateDesc"] = q => q.OrderByDescending(x => x.Schedule.ScheduledDate).ThenBy(x => x.Equipment.EquipmentCode).ThenBy(x => x.Result.DisplayOrder),
        ["dateAsc"] = q => q.OrderBy(x => x.Schedule.ScheduledDate).ThenBy(x => x.Equipment.EquipmentCode).ThenBy(x => x.Result.DisplayOrder),
        ["equipment"] = q => q.OrderBy(x => x.Equipment.EquipmentCode).ThenByDescending(x => x.Schedule.ScheduledDate).ThenBy(x => x.Result.DisplayOrder),
    };

    private static readonly Expression<Func<Row, InspectionListItemDto>> ToListItem = x => new InspectionListItemDto(
        x.Inspection == null ? null : x.Inspection.Id,
        x.Schedule.Id,
        x.Schedule.ScheduledDate,
        x.Equipment.Id,
        x.Equipment.EquipmentCode,
        x.Equipment.Name,
        x.Location.Name,
        x.Site.Name,
        x.Template.Name,
        x.Template.Version,
        x.Assignee.Id,
        x.Assignee.DisplayName,
        x.PerformerName,
        x.Inspection == null ? InspectionStatus.NotStarted : x.Inspection.Status,
        x.Inspection == null ? null : x.Inspection.Revision,
        x.Inspection == null ? null : x.Inspection.StartedAtUtc,
        x.Inspection == null ? null : x.Inspection.CompletedAtUtc,
        x.Inspection == null ? null : x.Inspection.ReviewedAtUtc,
        x.AbnormalCount);

    /// <summary>点検一覧（Manager：全点検実施状況 WEB-ADM-002 / Inspector：担当点検一覧 WEB-MEM-003）。</summary>
    public async Task<PagedResult<InspectionListItemDto>> SearchAsync(InspectionQuery query, CancellationToken ct)
    {
        var scope = ResolveScope(query.AssignedOperatorId);
        var page = query.ToPageRequest(ListSorts.Keys.ToHashSet(), "dateDesc");

        var q = Rows().Where(x => x.Inspection != null);
        if (scope is { } opId)
        {
            q = q.Where(x => x.Schedule.AssignedOperatorId == opId);
        }

        if (!query.IncludeCancelled)
        {
            q = q.Where(x => !x.Schedule.IsCancelled);
        }

        if (query.Status is { } status)
        {
            q = q.Where(x => x.Inspection!.Status == status);
        }

        q = ApplyCommonFilters(q, query.From, query.To, query.FactorySiteId, query.EquipmentId);
        return await q.ApplySort(page.Sort!, ListSorts).Select(ToListItem).ToPagedResultAsync(page, ct);
    }

    /// <summary>未実施一覧（WEB-ADM-004）。未取消かつ「実績なし または NotStarted」（Desktop版の抽出漏れを修正）。</summary>
    public async Task<PagedResult<InspectionListItemDto>> GetNotStartedAsync(InspectionWorklistQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(ListSorts.Keys.ToHashSet(), "dateAsc");
        var q = Rows().Where(x => !x.Schedule.IsCancelled && (x.Inspection == null || x.Inspection.Status == InspectionStatus.NotStarted));
        q = ApplyCommonFilters(q, query.From, query.To, query.FactorySiteId, query.EquipmentId);
        return await q.ApplySort(page.Sort!, ListSorts).Select(ToListItem).ToPagedResultAsync(page, ct);
    }

    /// <summary>承認待ち一覧（WEB-ADM-006）。Completed かつ予定未取消。既定は完了の古い順。</summary>
    public async Task<PagedResult<InspectionListItemDto>> GetApprovalPendingAsync(InspectionWorklistQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(ListSorts.Keys.ToHashSet(), "completedAsc");
        var q = Rows().Where(x => !x.Schedule.IsCancelled && x.Inspection != null && x.Inspection.Status == InspectionStatus.Completed);
        q = ApplyCommonFilters(q, query.From, query.To, query.FactorySiteId, query.EquipmentId);
        return await q.ApplySort(page.Sort!, ListSorts).Select(ToListItem).ToPagedResultAsync(page, ct);
    }

    /// <summary>
    /// 異常一覧（WEB-ADM-005）。IsAbnormal の結果単位。取消済み予定は除外し、
    /// 実施中の下書きの異常は含めない（Completed / Returned / Approved のみ）。
    /// </summary>
    public async Task<PagedResult<AbnormalResultDto>> GetAbnormalAsync(InspectionWorklistQuery query, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var page = query.ToPageRequest(AbnormalSorts.Keys.ToHashSet(), "dateDesc");

        var q = from r in db.InspectionResults.AsNoTracking()
                join i in db.Inspections.AsNoTracking() on r.InspectionId equals i.Id
                join s in db.InspectionSchedules.AsNoTracking() on i.InspectionScheduleId equals s.Id
                join e in db.Equipments.AsNoTracking() on s.EquipmentId equals e.Id
                join l in db.Locations.AsNoTracking() on e.LocationId equals l.Id
                join f in db.FactorySites.AsNoTracking() on l.FactorySiteId equals f.Id
                where r.IsAbnormal && !s.IsCancelled
                    && (i.Status == InspectionStatus.Completed || i.Status == InspectionStatus.Returned || i.Status == InspectionStatus.Approved)
                select new AbnormalRow
                {
                    Result = r,
                    Inspection = i,
                    Schedule = s,
                    Equipment = e,
                    Location = l,
                    Site = f,
                    PerformerName = db.Operators.Where(o => o.Id == i.PerformedByOperatorId).Select(o => o.DisplayName).FirstOrDefault(),
                    PhotoCount = db.InspectionPhotos.Count(p => p.InspectionResultId == r.Id && p.StorageState == PhotoStorageState.Ready),
                };

        if (query.From is { } from)
        {
            q = q.Where(x => x.Schedule.ScheduledDate >= from);
        }

        if (query.To is { } to)
        {
            q = q.Where(x => x.Schedule.ScheduledDate <= to);
        }

        if (query.FactorySiteId is { } siteId)
        {
            q = q.Where(x => x.Site.Id == siteId);
        }

        if (query.EquipmentId is { } equipmentId)
        {
            q = q.Where(x => x.Equipment.Id == equipmentId);
        }

        return await q.ApplySort(page.Sort!, AbnormalSorts)
            .Select(x => new AbnormalResultDto(
                x.Result.Id,
                x.Inspection.Id,
                x.Schedule.ScheduledDate,
                x.Equipment.Id,
                x.Equipment.EquipmentCode,
                x.Equipment.Name,
                x.Location.Name,
                x.Site.Name,
                x.Result.ItemName,
                x.Result.InputType,
                x.Result.CheckValue,
                x.Result.NumericValue,
                x.Result.Unit,
                x.Result.MinimumValueSnapshot,
                x.Result.MaximumValueSnapshot,
                x.Result.Comment,
                x.Inspection.Status,
                x.PerformerName,
                x.Inspection.CompletedAtUtc,
                x.PhotoCount))
            .ToPagedResultAsync(page, ct);
    }

    /// <summary>点検詳細（GET /inspections/{id}）。結果・スナップショット・写真メタデータを返す。</summary>
    public async Task<InspectionDetailDto> GetDetailAsync(Guid inspectionId, CancellationToken ct)
    {
        var scope = ResolveScope(null);
        var headerQuery = Rows().Where(x => x.Inspection != null && x.Inspection.Id == inspectionId);
        if (scope is { } opId)
        {
            headerQuery = headerQuery.Where(x => x.Schedule.AssignedOperatorId == opId);
        }

        var header = await headerQuery.SingleOrDefaultAsync(ct) ?? throw new NotFoundException("点検");
        var inspection = header.Inspection!;

        var results = await db.InspectionResults.AsNoTracking()
            .Where(r => r.InspectionId == inspectionId)
            .OrderBy(r => r.DisplayOrder)
            .ToListAsync(ct);
        var itemIds = results.Select(r => r.InspectionTemplateItemId).ToList();
        var required = await db.InspectionTemplateItems.AsNoTracking()
            .Where(t => itemIds.Contains(t.Id))
            .Select(t => new { t.Id, t.IsRequired })
            .ToDictionaryAsync(t => t.Id, t => t.IsRequired, ct);
        var photos = (await db.InspectionPhotos.AsNoTracking()
                .Where(p => p.InspectionId == inspectionId && p.StorageState == PhotoStorageState.Ready)
                .OrderBy(p => p.DisplayOrder)
                .ToListAsync(ct))
            .ToLookup(p => p.InspectionResultId);

        return new InspectionDetailDto(
            inspection.Id,
            header.Schedule.Id,
            header.Schedule.ScheduledDate,
            header.Schedule.IsCancelled,
            header.Equipment.Id,
            header.Equipment.EquipmentCode,
            header.Equipment.Name,
            header.Equipment.EquipmentType,
            header.Location.Name,
            header.Site.Name,
            header.Template.Id,
            header.Template.TemplateCode,
            header.Template.Name,
            header.Template.Version,
            header.Assignee.Id,
            header.Assignee.DisplayName,
            inspection.PerformedByOperatorId,
            header.PerformerName,
            inspection.Status,
            inspection.Revision,
            inspection.StartedAtUtc,
            inspection.CompletedAtUtc,
            inspection.ReviewedAtUtc,
            inspection.ReturnReason,
            results.Count(r => r.IsAbnormal),
            results.Select(r => new InspectionResultDto(
                r.Id,
                r.InspectionTemplateItemId,
                r.DisplayOrder,
                r.ItemName,
                r.InputType,
                r.Unit,
                r.MinimumValueSnapshot,
                r.MaximumValueSnapshot,
                required.GetValueOrDefault(r.InspectionTemplateItemId),
                r.CheckValue,
                r.NumericValue,
                r.TextValue,
                r.IsAbnormal,
                r.Comment,
                photos[r.Id].Select(p => new InspectionPhotoDto(
                    p.Id, p.Caption, p.ContentType, p.FileSize, p.DisplayOrder, p.CapturedAtUtc, $"/api/v1/photos/{p.Id}/content")).ToList()))
                .ToList());
    }

    private Guid? ResolveScope(Guid? requestedOperatorId)
    {
        if (currentUser.IsInRole(RoleNames.MaintenanceManager))
        {
            return requestedOperatorId;
        }

        if (currentUser.IsInRole(RoleNames.Inspector) && currentUser.OperatorId is { } self)
        {
            return self;
        }

        throw new ForbiddenException();
    }

    private static IQueryable<Row> ApplyCommonFilters(IQueryable<Row> q, DateOnly? from, DateOnly? to, Guid? siteId, Guid? equipmentId)
    {
        if (from is { } f)
        {
            q = q.Where(x => x.Schedule.ScheduledDate >= f);
        }

        if (to is { } t)
        {
            q = q.Where(x => x.Schedule.ScheduledDate <= t);
        }

        if (siteId is { } sid)
        {
            q = q.Where(x => x.Site.Id == sid);
        }

        if (equipmentId is { } eid)
        {
            q = q.Where(x => x.Equipment.Id == eid);
        }

        return q;
    }

    private IQueryable<Row> Rows()
        => from s in db.InspectionSchedules.AsNoTracking()
           join e in db.Equipments.AsNoTracking() on s.EquipmentId equals e.Id
           join l in db.Locations.AsNoTracking() on e.LocationId equals l.Id
           join f in db.FactorySites.AsNoTracking() on l.FactorySiteId equals f.Id
           join t in db.InspectionTemplates.AsNoTracking() on s.InspectionTemplateId equals t.Id
           join o in db.Operators.AsNoTracking() on s.AssignedOperatorId equals o.Id
           join i in db.Inspections.AsNoTracking() on s.Id equals i.InspectionScheduleId into gj
           from i in gj.DefaultIfEmpty()
           select new Row
           {
               Schedule = s,
               Equipment = e,
               Location = l,
               Site = f,
               Template = t,
               Assignee = o,
               Inspection = i,
               PerformerName = i == null
                   ? null
                   : db.Operators.Where(p => p.Id == i.PerformedByOperatorId).Select(p => p.DisplayName).FirstOrDefault(),
               AbnormalCount = i == null ? 0 : db.InspectionResults.Count(r => r.InspectionId == i.Id && r.IsAbnormal),
           };

    private sealed class Row
    {
        public required InspectionSchedule Schedule { get; init; }

        public required Equipment Equipment { get; init; }

        public required Location Location { get; init; }

        public required FactorySite Site { get; init; }

        public required InspectionTemplate Template { get; init; }

        public required Operator Assignee { get; init; }

        public Inspection? Inspection { get; init; }

        public string? PerformerName { get; init; }

        public int AbnormalCount { get; init; }
    }

    private sealed class AbnormalRow
    {
        public required InspectionResult Result { get; init; }

        public required Inspection Inspection { get; init; }

        public required InspectionSchedule Schedule { get; init; }

        public required Equipment Equipment { get; init; }

        public required Location Location { get; init; }

        public required FactorySite Site { get; init; }

        public string? PerformerName { get; init; }

        public int PhotoCount { get; init; }
    }
}
