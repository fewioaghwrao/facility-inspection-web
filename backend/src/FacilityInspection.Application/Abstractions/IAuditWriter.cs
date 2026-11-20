using FacilityInspection.Domain.AuditLogs;

namespace FacilityInspection.Application.Abstractions;

public interface IAuditWriter
{
    /// <summary>
    /// 業務更新と同じトランザクションで保存する監査ログを追加する（SaveChanges は呼び出し側）。
    /// </summary>
    void Add(
        AuditActionType action,
        AuditEntityType entityType,
        Guid? entityId,
        object? before = null,
        object? after = null,
        string? reason = null,
        bool succeeded = true,
        Guid? operatorId = null);

    /// <summary>
    /// 業務トランザクションと独立して即時保存する（ログイン失敗など）。
    /// </summary>
    Task WriteIndependentAsync(
        AuditActionType action,
        AuditEntityType entityType,
        Guid? entityId,
        bool succeeded,
        string? reason = null,
        Guid? operatorId = null,
        CancellationToken cancellationToken = default);
}
