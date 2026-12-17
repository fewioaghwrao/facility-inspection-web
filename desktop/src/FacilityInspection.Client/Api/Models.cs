using System.Text.Json;

namespace FacilityInspection.Client.Api;

// バックエンド（ASP.NET Core）の DTO に対応する型。列挙型は文字列名で受け渡す（詳細設計書 3.2）。
// frontend/lib/api/types.ts と同じ形にそろえている。バックエンドのプロジェクトは参照しない（API 契約だけに依存する）。

public enum Role { Inspector, MaintenanceManager }

public enum InspectionStatus { NotStarted, InProgress, Completed, Returned, Approved }

public enum InputType { NormalAbnormal, DoneNotDone, Numeric, Text }

public enum EquipmentType { AirCompressor, CoolingWaterPump, Ventilation, DustCollector, Other }

public enum EquipmentStatus { InService, UnderMaintenance, Suspended, Retired }

public enum PhotoStorageState { Staging, Ready, PendingDelete }

public enum AuditActionType
{
    Create, Update, Delete, Cancel, InspectionStart, InspectionComplete, DraftSave, PhotoAdded, PhotoDeleted,
    InspectionResume, InspectionStartCancel, Approve, ReturnForCorrection, Login, Logout, LoginFailed, Backup, Restore,
}

public enum AuditEntityType
{
    Inspection, InspectionSchedule, Equipment, InspectionTemplate, Operator, InspectionPhoto, FactorySite, Location, Database, System,
}

public sealed record Me(Guid OperatorId, string LoginId, string DisplayName, Role? Role);

public sealed record CsrfToken(string Token, string HeaderName);

public sealed record Paged<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, string Sort);

// ---- 予定 ----
public sealed record ScheduleCalendarDay(DateOnly Date, int Total, int NotStarted, int InProgress, int Completed, int Returned, int Approved);

public sealed record Schedule(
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

public sealed record ScheduleInput(DateOnly ScheduledDate, Guid EquipmentId, Guid InspectionTemplateId, Guid AssignedOperatorId, string? Notes);

// ---- 点検 ----
public sealed record InspectionPhoto(
    Guid Id, string? Caption, string ContentType, long FileSize, int DisplayOrder, DateTimeOffset CapturedAtUtc, string ContentUrl);

public sealed record InspectionResult(
    Guid Id,
    Guid TemplateItemId,
    int DisplayOrder,
    string ItemName,
    InputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    bool IsRequired,
    bool? CheckValue,
    decimal? NumericValue,
    string? TextValue,
    bool IsAbnormal,
    string? Comment,
    IReadOnlyList<InspectionPhoto> Photos);

public sealed record InspectionDetail(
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
    IReadOnlyList<InspectionResult> Results);

public sealed record InspectionListItem(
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

public sealed record AbnormalResult(
    Guid ResultId,
    Guid InspectionId,
    DateOnly ScheduledDate,
    Guid EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    string LocationName,
    string FactorySiteName,
    string ItemName,
    InputType InputType,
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

public sealed record InspectionState(Guid InspectionId, InspectionStatus Status, long Revision, DateTimeOffset SavedAtUtc);

public sealed record DraftItem(Guid TemplateItemId, bool? CheckValue, decimal? NumericValue, string? TextValue, string? Comment);

public sealed record PhotoUploaded(
    Guid PhotoId,
    Guid InspectionId,
    Guid InspectionResultId,
    long Revision,
    PhotoStorageState StorageState,
    string ContentType,
    long FileSize,
    int Width,
    int Height,
    string ContentUrl);

public sealed record PhotoDeleted(Guid PhotoId, Guid InspectionId, long Revision);

// ---- ダッシュボード ----
public sealed record DaySummary(int Total, int NotStarted, int InProgress, int Completed, int Returned, int Approved, decimal? ProgressRate);

public sealed record AbnormalSummary(DateOnly From, DateOnly To, int ResultCount, int InspectionCount);

public sealed record TrendDay(DateOnly Date, int Total, int Done);

public sealed record Dashboard(
    DateOnly Date,
    DaySummary Today,
    int OverdueNotStarted,
    int OverdueInProgress,
    int ApprovalPending,
    int AwaitingRework,
    AbnormalSummary Abnormal,
    IReadOnlyList<TrendDay> Trend,
    IReadOnlyList<InspectionListItem> PendingApprovals,
    IReadOnlyList<AbnormalResult> RecentAbnormal,
    DateTimeOffset GeneratedAtUtc);

// ---- マスタ ----
public sealed record FactorySite(
    Guid Id, string Code, string Name, string? Description, bool IsActive, DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc);

public sealed record Location(
    Guid Id,
    Guid FactorySiteId,
    string FactorySiteCode,
    string FactorySiteName,
    string Code,
    string Name,
    string? Floor,
    string? Description,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record Equipment(
    Guid Id,
    Guid LocationId,
    string LocationCode,
    string LocationName,
    Guid FactorySiteId,
    string FactorySiteCode,
    string FactorySiteName,
    string EquipmentCode,
    string Name,
    EquipmentType EquipmentType,
    string? Manufacturer,
    string? ModelNumber,
    string? SerialNumber,
    DateOnly? InstalledOn,
    EquipmentStatus Status,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record EquipmentCreate(
    Guid LocationId,
    string EquipmentCode,
    string Name,
    EquipmentType EquipmentType,
    string? Manufacturer,
    string? ModelNumber,
    string? SerialNumber,
    DateOnly? InstalledOn,
    string? Notes);

public sealed record EquipmentUpdate(
    Guid LocationId,
    string Name,
    string? Manufacturer,
    string? ModelNumber,
    string? SerialNumber,
    DateOnly? InstalledOn,
    string? Notes,
    EquipmentStatus Status);

public sealed record TemplateSummary(
    Guid Id,
    string TemplateCode,
    string Name,
    EquipmentType EquipmentType,
    int Version,
    bool IsActive,
    bool IsPublished,
    DateTimeOffset? PublishedAtUtc,
    int ItemCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record TemplateItem(
    Guid Id,
    string ItemName,
    InputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    int DisplayOrder,
    bool IsRequired,
    bool IsActive,
    string? Description);

public sealed record TemplateDetail(
    Guid Id,
    string TemplateCode,
    string Name,
    EquipmentType EquipmentType,
    int Version,
    bool IsActive,
    bool IsPublished,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<TemplateItem> Items);

public sealed record TemplateItemInput(
    string ItemName,
    InputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    int DisplayOrder,
    bool IsRequired,
    bool IsActive,
    string? Description);

public sealed record Operator(
    Guid Id,
    string LoginId,
    string DisplayName,
    Role? Role,
    bool IsActive,
    bool IsLockedOut,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

// ---- 監査 ----
public sealed record AuditLog(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    Guid? OperatorId,
    string? OperatorName,
    AuditActionType ActionType,
    AuditEntityType EntityType,
    Guid? EntityId,
    JsonElement? Before,
    JsonElement? After,
    string? Reason,
    bool Succeeded,
    string? CorrelationId);

