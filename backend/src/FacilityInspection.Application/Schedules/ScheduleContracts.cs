using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;

namespace FacilityInspection.Application.Schedules;

/// <param name="InspectionStatus">点検実績が欠損している移行データも NotStarted として返す（要件定義書 5.1）。</param>
/// <param name="InspectionRevision">点検の楽観的同時実行制御用 Revision（実績なしは null）。</param>
public sealed record ScheduleDto(
    Guid Id,
    DateOnly ScheduledDate,
    Guid EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    EquipmentType EquipmentType,
    Guid LocationId,
    string LocationName,
    Guid FactorySiteId,
    string FactorySiteName,
    Guid InspectionTemplateId,
    string TemplateCode,
    string TemplateName,
    int TemplateVersion,
    Guid AssignedOperatorId,
    string AssignedOperatorName,
    string? Notes,
    bool IsCancelled,
    Guid? InspectionId,
    InspectionStatus InspectionStatus,
    long? InspectionRevision,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

/// <param name="ScheduledDate">業務日（Asia/Tokyo）。YYYY-MM-DD。当日以降。</param>
public sealed record CreateScheduleRequest(
    DateOnly ScheduledDate,
    Guid EquipmentId,
    Guid InspectionTemplateId,
    Guid AssignedOperatorId,
    string? Notes);

/// <summary>点検開始前（NotStarted）の予定のみ変更できる。</summary>
public sealed record UpdateScheduleRequest(
    DateOnly ScheduledDate,
    Guid EquipmentId,
    Guid InspectionTemplateId,
    Guid AssignedOperatorId,
    string? Notes);

/// <param name="Reason">取消理由（任意・監査ログに記録）。</param>
public sealed record CancelScheduleRequest(string? Reason);

public sealed class ScheduleQuery : ListQuery
{
    /// <summary>予定日の下限（含む）。</summary>
    public DateOnly? From { get; init; }

    /// <summary>予定日の上限（含む）。</summary>
    public DateOnly? To { get; init; }

    public Guid? FactorySiteId { get; init; }

    public Guid? EquipmentId { get; init; }

    /// <summary>Manager のみ有効。Inspector は常に自分の予定に限定される。</summary>
    public Guid? AssignedOperatorId { get; init; }

    public InspectionStatus? Status { get; init; }

    public bool IncludeCancelled { get; init; }
}

public sealed class ScheduleCalendarQuery
{
    public DateOnly From { get; init; }

    public DateOnly To { get; init; }

    /// <summary>Manager のみ有効。</summary>
    public Guid? AssignedOperatorId { get; init; }
}

/// <summary>月カレンダー用の日別件数（取消済みを除く）。WEB-MEM-001 / WEB-ADM-011。</summary>
public sealed record ScheduleCalendarDay(
    DateOnly Date,
    int Total,
    int NotStarted,
    int InProgress,
    int Completed,
    int Returned,
    int Approved);

public static class ScheduleErrorCodes
{
    public const string EquipmentNotInService = "equipment_not_in_service";
    public const string TemplateNotActive = "template_not_active";
    public const string RangeTooLarge = "range_too_large";
}
