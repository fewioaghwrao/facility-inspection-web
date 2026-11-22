using System.Linq.Expressions;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Application.Schedules;

/// <summary>
/// 点検予定（WEB-ADM-011 / WEB-MEM-001～002）。詳細設計書 6.1 / 6.2。
/// 作成時に Inspection(NotStarted) を同じ SaveChanges で作り、同一設備・同日の重複は部分UNIQUE で最終保証する。
/// </summary>
public sealed class ScheduleService(
    IAppDbContext db,
    IIdentityService identity,
    IClock clock,
    ICurrentUser currentUser,
    IAuditWriter audit)
{
    public const int MaxCalendarDays = 62;

    private static readonly Dictionary<string, Func<IQueryable<Row>, IOrderedQueryable<Row>>> Sorts = new()
    {
        ["dateAsc"] = q => q.OrderBy(x => x.Schedule.ScheduledDate).ThenBy(x => x.Equipment.EquipmentCode),
        ["dateDesc"] = q => q.OrderByDescending(x => x.Schedule.ScheduledDate).ThenBy(x => x.Equipment.EquipmentCode),
        ["equipment"] = q => q.OrderBy(x => x.Equipment.EquipmentCode).ThenBy(x => x.Schedule.ScheduledDate),
        ["operator"] = q => q.OrderBy(x => x.Operator.DisplayName).ThenBy(x => x.Schedule.ScheduledDate),
    };

    private static readonly Expression<Func<Row, ScheduleDto>> ToDto = x => new ScheduleDto(
        x.Schedule.Id,
        x.Schedule.ScheduledDate,
        x.Equipment.Id,
        x.Equipment.EquipmentCode,
        x.Equipment.Name,
        x.Equipment.EquipmentType,
        x.Location.Id,
        x.Location.Name,
        x.Site.Id,
        x.Site.Name,
        x.Template.Id,
        x.Template.TemplateCode,
        x.Template.Name,
        x.Template.Version,
        x.Operator.Id,
        x.Operator.DisplayName,
        x.Schedule.Notes,
        x.Schedule.IsCancelled,
        x.Inspection == null ? null : x.Inspection.Id,
        x.Inspection == null ? InspectionStatus.NotStarted : x.Inspection.Status,
        x.Inspection == null ? null : x.Inspection.Revision,
        x.Schedule.CreatedAtUtc,
        x.Schedule.UpdatedAtUtc);

    public async Task<PagedResult<ScheduleDto>> SearchAsync(ScheduleQuery query, CancellationToken ct)
    {
        var scopeOperatorId = ResolveScope(query.AssignedOperatorId);
        var page = query.ToPageRequest(Sorts.Keys.ToHashSet(), "dateAsc");

        var q = Rows();
        if (scopeOperatorId is { } opId)
        {
            q = q.Where(x => x.Schedule.AssignedOperatorId == opId);
        }

        if (!query.IncludeCancelled)
        {
            q = q.Where(x => !x.Schedule.IsCancelled);
        }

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
            q = q.Where(x => x.Schedule.EquipmentId == equipmentId);
        }

        if (query.Status is { } status)
        {
            // 実績なし（移行データ）は NotStarted として扱う（詳細設計書 6.7）
            q = status == InspectionStatus.NotStarted
                ? q.Where(x => x.Inspection == null || x.Inspection.Status == InspectionStatus.NotStarted)
                : q.Where(x => x.Inspection != null && x.Inspection.Status == status);
        }

        return await q.ApplySort(page.Sort!, Sorts).Select(ToDto).ToPagedResultAsync(page, ct);
    }

    public async Task<ScheduleDto> GetAsync(Guid id, CancellationToken ct)
    {
        var scopeOperatorId = ResolveScope(null);
        var q = Rows().Where(x => x.Schedule.Id == id);
        if (scopeOperatorId is { } opId)
        {
            // 担当外は存在を秘匿して 404（基本設計書 5.1）
            q = q.Where(x => x.Schedule.AssignedOperatorId == opId);
        }

        return await q.Select(ToDto).SingleOrDefaultAsync(ct) ?? throw new NotFoundException("点検予定");
    }

    /// <summary>日別の件数（取消済みは除外）。期間は最大 <see cref="MaxCalendarDays"/> 日。</summary>
    public async Task<IReadOnlyList<ScheduleCalendarDay>> GetCalendarAsync(ScheduleCalendarQuery query, CancellationToken ct)
    {
        var scopeOperatorId = ResolveScope(query.AssignedOperatorId);
        if (query.To < query.From)
        {
            throw new RequestValidationException("to は from 以降の日付を指定してください。");
        }

        if (query.To.DayNumber - query.From.DayNumber + 1 > MaxCalendarDays)
        {
            throw new RequestValidationException($"期間は最大{MaxCalendarDays}日です。");
        }

        var q = from s in db.InspectionSchedules.AsNoTracking()
                join i in db.Inspections.AsNoTracking() on s.Id equals i.InspectionScheduleId into gj
                from i in gj.DefaultIfEmpty()
                where !s.IsCancelled && s.ScheduledDate >= query.From && s.ScheduledDate <= query.To
                select new { s.ScheduledDate, s.AssignedOperatorId, Status = i == null ? InspectionStatus.NotStarted : i.Status };
        if (scopeOperatorId is { } opId)
        {
            q = q.Where(x => x.AssignedOperatorId == opId);
        }

        // 期間が短いため件数集計はメモリで行う
        var rows = await q.Select(x => new { x.ScheduledDate, x.Status }).ToListAsync(ct);
        return rows
            .GroupBy(x => x.ScheduledDate)
            .OrderBy(g => g.Key)
            .Select(g => new ScheduleCalendarDay(
                g.Key,
                g.Count(),
                g.Count(x => x.Status == InspectionStatus.NotStarted),
                g.Count(x => x.Status == InspectionStatus.InProgress),
                g.Count(x => x.Status == InspectionStatus.Completed),
                g.Count(x => x.Status == InspectionStatus.Returned),
                g.Count(x => x.Status == InspectionStatus.Approved)))
            .ToList();
    }

    public async Task<ScheduleDto> CreateAsync(CreateScheduleRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        await ValidateTargetsAsync(request.EquipmentId, request.InspectionTemplateId, request.AssignedOperatorId, ct);
        await EnsureNoDuplicateAsync(request.EquipmentId, request.ScheduledDate, null, ct);

        var now = clock.UtcNow;
        var schedule = new InspectionSchedule(
            Guid.CreateVersion7(),
            request.ScheduledDate,
            request.EquipmentId,
            request.InspectionTemplateId,
            request.AssignedOperatorId,
            request.Notes,
            clock.TodayInBusinessZone,
            now);
        var inspection = new Inspection(Guid.CreateVersion7(), schedule.Id, now);

        db.InspectionSchedules.Add(schedule);
        db.Inspections.Add(inspection);
        audit.Add(AuditActionType.Create, AuditEntityType.InspectionSchedule, schedule.Id, after: Snapshot(schedule));

        // 予定・実績・監査を1回の SaveChanges（＝1トランザクション）で保存。
        // 同時作成で部分UNIQUE違反になった場合は API 層で 409 schedule_duplicate に変換される。
        await db.SaveChangesAsync(ct);
        return await GetAsync(schedule.Id, ct);
    }

    public async Task<ScheduleDto> UpdateAsync(Guid id, UpdateScheduleRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var (schedule, inspection) = await FindForChangeAsync(id, ct);

        await ValidateTargetsAsync(request.EquipmentId, request.InspectionTemplateId, request.AssignedOperatorId, ct);
        if (schedule.EquipmentId != request.EquipmentId || schedule.ScheduledDate != request.ScheduledDate)
        {
            await EnsureNoDuplicateAsync(request.EquipmentId, request.ScheduledDate, schedule.Id, ct);
        }

        var now = clock.UtcNow;
        var before = Snapshot(schedule);
        schedule.Update(
            request.ScheduledDate,
            request.EquipmentId,
            request.InspectionTemplateId,
            request.AssignedOperatorId,
            request.Notes,
            inspection?.Status,
            clock.TodayInBusinessZone,
            now);
        inspection?.MarkScheduleChanged(now);

        audit.Add(AuditActionType.Update, AuditEntityType.InspectionSchedule, schedule.Id, before, Snapshot(schedule));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>取消（物理削除しない）。取消後は同じ設備・同日に新しい予定を作れる（DB-03）。</summary>
    public async Task<ScheduleDto> CancelAsync(Guid id, CancelScheduleRequest request, CancellationToken ct)
    {
        currentUser.EnsureManager();
        var (schedule, inspection) = await FindForChangeAsync(id, ct);

        var now = clock.UtcNow;
        schedule.Cancel(inspection?.Status, now);
        inspection?.MarkScheduleChanged(now);

        audit.Add(AuditActionType.Cancel, AuditEntityType.InspectionSchedule, schedule.Id,
            new { IsCancelled = false }, new { IsCancelled = true }, reason: request.Reason);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// Inspector は自分の予定に限定し、Manager は指定があればその担当者で絞る。
    /// 戻り値が null なら全件。
    /// </summary>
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

    private async Task<(InspectionSchedule Schedule, Inspection? Inspection)> FindForChangeAsync(Guid id, CancellationToken ct)
    {
        var schedule = await db.InspectionSchedules.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("点検予定");
        var inspection = await db.Inspections.SingleOrDefaultAsync(x => x.InspectionScheduleId == id, ct);
        return (schedule, inspection);
    }

    /// <summary>
    /// 詳細設計書 6.1 の 3～5：設備は InService かつ場所・工場が有効、テンプレートは公開済みの有効版で設備種別が一致、
    /// 担当者は有効な Inspector。
    /// </summary>
    private async Task ValidateTargetsAsync(Guid equipmentId, Guid templateId, Guid operatorId, CancellationToken ct)
    {
        var equipment = await (
            from e in db.Equipments.AsNoTracking()
            join l in db.Locations.AsNoTracking() on e.LocationId equals l.Id
            join s in db.FactorySites.AsNoTracking() on l.FactorySiteId equals s.Id
            where e.Id == equipmentId
            select new { e.EquipmentType, e.Status, LocationActive = l.IsActive, SiteActive = s.IsActive }).SingleOrDefaultAsync(ct)
            ?? throw Invalid("equipmentId", "設備が存在しません。");
        if (equipment.Status != EquipmentStatus.InService)
        {
            throw new ConflictException(ScheduleErrorCodes.EquipmentNotInService, "稼働中（InService）の設備のみ予定を登録できます。");
        }

        if (!equipment.LocationActive || !equipment.SiteActive)
        {
            throw new ConflictException(MasterErrorCodes.InactiveReference, "無効な設置場所・工場の設備には予定を登録できません。");
        }

        var template = await db.InspectionTemplates.AsNoTracking()
            .Where(t => t.Id == templateId)
            .Select(t => new { t.EquipmentType, t.IsActive, Published = t.PublishedAtUtc != null })
            .SingleOrDefaultAsync(ct)
            ?? throw Invalid("inspectionTemplateId", "テンプレートが存在しません。");
        if (!template.IsActive || !template.Published)
        {
            throw new ConflictException(ScheduleErrorCodes.TemplateNotActive, "公開済みの有効なテンプレートを指定してください。");
        }

        if (template.EquipmentType != equipment.EquipmentType)
        {
            throw Invalid("inspectionTemplateId", "テンプレートの設備種別が設備と一致しません。");
        }

        var op = await db.Operators.AsNoTracking()
            .Where(o => o.Id == operatorId)
            .Select(o => new { o.AuthUserId, o.IsActive })
            .SingleOrDefaultAsync(ct)
            ?? throw Invalid("assignedOperatorId", "担当者が存在しません。");
        if (!op.IsActive || await identity.GetRoleAsync(op.AuthUserId, ct) != RoleNames.Inspector)
        {
            throw Invalid("assignedOperatorId", "有効な点検担当者（Inspector）を指定してください。");
        }
    }

    /// <summary>利用者向けの事前チェック。最終保証は部分UNIQUE ux_schedules_equipment_date_active。</summary>
    private async Task EnsureNoDuplicateAsync(Guid equipmentId, DateOnly date, Guid? excludingScheduleId, CancellationToken ct)
    {
        var exists = await db.InspectionSchedules.AnyAsync(
            s => s.EquipmentId == equipmentId && s.ScheduledDate == date && !s.IsCancelled
                && (excludingScheduleId == null || s.Id != excludingScheduleId),
            ct);
        if (exists)
        {
            throw new ConflictException(ErrorCodes.ScheduleDuplicate, "同じ設備・同じ日の予定が既に登録されています。");
        }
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
           select new Row { Schedule = s, Equipment = e, Location = l, Site = f, Template = t, Operator = o, Inspection = i };

    private static RequestValidationException Invalid(string field, string message)
        => new(message, new Dictionary<string, string[]> { [field] = [message] });

    private static object Snapshot(InspectionSchedule s) => new
    {
        s.ScheduledDate,
        s.EquipmentId,
        s.InspectionTemplateId,
        s.AssignedOperatorId,
        s.Notes,
        s.IsCancelled,
    };

    private sealed class Row
    {
        public required InspectionSchedule Schedule { get; init; }

        public required Equipment Equipment { get; init; }

        public required Location Location { get; init; }

        public required FactorySite Site { get; init; }

        public required InspectionTemplate Template { get; init; }

        public required Operator Operator { get; init; }

        public Inspection? Inspection { get; init; }
    }
}
