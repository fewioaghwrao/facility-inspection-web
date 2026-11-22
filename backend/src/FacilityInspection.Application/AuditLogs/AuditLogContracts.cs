using System.Text.Json;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;

namespace FacilityInspection.Application.AuditLogs;

/// <param name="OperatorName">操作者の表示名（ログイン失敗など操作者不明は null）。</param>
/// <param name="Before">変更前の要約（JSON）。</param>
/// <param name="After">変更後の要約（JSON）。</param>
public sealed record AuditLogDto(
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

/// <summary>監査ログ検索（WEB-ADM-013）。期間は業務日（Asia/Tokyo）で指定する。</summary>
public sealed class AuditLogQuery : ListQuery
{
    public AuditLogQuery()
    {
        // 操作履歴の初期件数（詳細設計書 11.4）
        PageSize = 10;
    }

    /// <summary>発生日の下限（含む、業務日）。</summary>
    public DateOnly? From { get; init; }

    /// <summary>発生日の上限（含む、業務日）。</summary>
    public DateOnly? To { get; init; }

    public Guid? OperatorId { get; init; }

    public AuditActionType? ActionType { get; init; }

    public AuditEntityType? EntityType { get; init; }

    public Guid? EntityId { get; init; }

    /// <summary>true：成功のみ / false：失敗のみ（ログイン失敗の確認など）。</summary>
    public bool? Succeeded { get; init; }
}
