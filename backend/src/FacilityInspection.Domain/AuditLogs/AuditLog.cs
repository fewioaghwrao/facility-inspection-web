using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.AuditLogs;

/// <summary>
/// 監査ログ。作成後は変更しない（setter を公開しない）。BeforeValue/AfterValue は公開可能な変更要約の JSON（jsonb）。
/// パスワード・Cookie・写真本体は記録しない（詳細設計書 4.13）。
/// </summary>
public sealed class AuditLog
{
    public const int ReasonMaxLength = 1000;
    public const int CorrelationIdMaxLength = 100;

    private AuditLog()
    {
    }

    public AuditLog(
        Guid id,
        DateTimeOffset occurredAtUtc,
        Guid? operatorId,
        AuditActionType actionType,
        AuditEntityType entityType,
        Guid? entityId,
        string? beforeValueJson,
        string? afterValueJson,
        string? reason,
        bool succeeded,
        string? correlationId)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        OccurredAtUtc = Guard.Utc(occurredAtUtc);
        OperatorId = operatorId;
        ActionType = Guard.Defined(actionType, nameof(ActionType));
        EntityType = Guard.Defined(entityType, nameof(EntityType));
        EntityId = entityId;
        BeforeValue = beforeValueJson;
        AfterValue = afterValueJson;
        Reason = Truncate(reason?.Trim(), ReasonMaxLength);
        Succeeded = succeeded;
        CorrelationId = Truncate(correlationId, CorrelationIdMaxLength);
    }

    public Guid Id { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public Guid? OperatorId { get; private set; }

    public AuditActionType ActionType { get; private set; }

    public AuditEntityType EntityType { get; private set; }

    public Guid? EntityId { get; private set; }

    public string? BeforeValue { get; private set; }

    public string? AfterValue { get; private set; }

    public string? Reason { get; private set; }

    public bool Succeeded { get; private set; }

    public string? CorrelationId { get; private set; }

    private static string? Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];
}
