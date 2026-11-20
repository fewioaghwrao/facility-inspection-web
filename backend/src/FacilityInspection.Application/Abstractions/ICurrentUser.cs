namespace FacilityInspection.Application.Abstractions;

/// <summary>認証済みの操作者。値は Cookie のクレームから得る（クライアント送信値を信頼しない）。</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid? AuthUserId { get; }

    Guid? OperatorId { get; }

    string? DisplayName { get; }

    bool IsInRole(string roleName);

    string? CorrelationId { get; }
}
