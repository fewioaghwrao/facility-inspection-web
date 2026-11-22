using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;

namespace FacilityInspection.Application.Inspections;

// ---------- リクエスト ----------

/// <param name="ExpectedRevision">画面表示時の Revision。状態が変わる開始（NotStarted / Returned → InProgress）では必須。</param>
public sealed record StartInspectionRequest(long? ExpectedRevision);

/// <summary>下書き。全項目スナップショット送信（未送信項目の扱いを曖昧にしない：詳細設計書 6.4）。</summary>
public sealed record SaveDraftRequest(long ExpectedRevision, IReadOnlyList<DraftItemInput> Items);

public sealed record DraftItemInput(
    Guid TemplateItemId,
    bool? CheckValue,
    decimal? NumericValue,
    string? TextValue,
    string? Comment);

/// <summary>完了・承認。完了は DB 保存済みの結果を正とし、結果値は再送しない（詳細設計書 6.5）。</summary>
public sealed record RevisionRequest(long ExpectedRevision);

public sealed record ReturnInspectionRequest(long ExpectedRevision, string Reason);

// ---------- レスポンス ----------

/// <summary>状態変更 API の共通レスポンス。画面は返された Revision を次の更新に使う。</summary>
public sealed record InspectionStateResponse(Guid InspectionId, InspectionStatus Status, long Revision, DateTimeOffset SavedAtUtc);

public sealed record InspectionDetailDto(
    Guid Id,
    Guid ScheduleId,
    DateOnly ScheduledDate,
    bool IsScheduleCancelled,
    Guid EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    EquipmentType EquipmentType,
    string LocationName,
    string FactorySiteName,
    Guid InspectionTemplateId,
    string TemplateCode,
    string TemplateName,
    int TemplateVersion,
    Guid AssignedOperatorId,
    string AssignedOperatorName,
    Guid? PerformedByOperatorId,
    string? PerformedByOperatorName,
    InspectionStatus Status,
    long Revision,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    string? ReturnReason,
    int AbnormalCount,
    IReadOnlyList<InspectionResultDto> Results);

/// <summary>結果は開始時のスナップショット（項目名・単位・判定基準）を表示に使う。</summary>
public sealed record InspectionResultDto(
    Guid Id,
    Guid TemplateItemId,
    int DisplayOrder,
    string ItemName,
    InspectionInputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    bool IsRequired,
    bool? CheckValue,
    decimal? NumericValue,
    string? TextValue,
    bool IsAbnormal,
    string? Comment,
    IReadOnlyList<InspectionPhotoDto> Photos);

/// <summary>写真はパスを返さず、認可付きの取得 URL のみ返す（詳細設計書 9.2）。</summary>
public sealed record InspectionPhotoDto(
    Guid Id,
    string? Caption,
    string ContentType,
    long FileSize,
    int DisplayOrder,
    DateTimeOffset CapturedAtUtc,
    string ContentUrl);

/// <param name="InspectionId">実績が欠損した移行データでは null（未実施一覧のみ）。</param>
public sealed record InspectionListItemDto(
    Guid? InspectionId,
    Guid ScheduleId,
    DateOnly ScheduledDate,
    Guid EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    string LocationName,
    string FactorySiteName,
    string TemplateName,
    int TemplateVersion,
    Guid AssignedOperatorId,
    string AssignedOperatorName,
    string? PerformedByOperatorName,
    InspectionStatus Status,
    long? Revision,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    int AbnormalCount);

/// <summary>異常一覧（結果単位：WEB-ADM-005）。</summary>
public sealed record AbnormalResultDto(
    Guid ResultId,
    Guid InspectionId,
    DateOnly ScheduledDate,
    Guid EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    string LocationName,
    string FactorySiteName,
    string ItemName,
    InspectionInputType InputType,
    bool? CheckValue,
    decimal? NumericValue,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    string? Comment,
    InspectionStatus Status,
    string? PerformedByOperatorName,
    DateTimeOffset? CompletedAtUtc,
    int PhotoCount);

// ---------- クエリ ----------

public sealed class InspectionQuery : ListQuery
{
    public InspectionQuery()
    {
        // 点検者一覧・状態一覧の初期件数（詳細設計書 11.4）
        PageSize = PageRequest.DefaultPageSize;
    }

    public InspectionStatus? Status { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public Guid? FactorySiteId { get; init; }

    public Guid? EquipmentId { get; init; }

    /// <summary>Manager のみ有効。Inspector は常に自分の担当に限定。</summary>
    public Guid? AssignedOperatorId { get; init; }

    public bool IncludeCancelled { get; init; }
}

/// <summary>未実施・承認待ち・異常一覧（Manager）。</summary>
public sealed class InspectionWorklistQuery : ListQuery
{
    public InspectionWorklistQuery()
    {
        PageSize = PageRequest.DefaultPageSize;
    }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public Guid? FactorySiteId { get; init; }

    public Guid? EquipmentId { get; init; }
}

public static class InspectionErrorCodes
{
    public const string ScheduleCancelled = "schedule_cancelled";
    public const string RevisionRequired = "revision_required";
}
