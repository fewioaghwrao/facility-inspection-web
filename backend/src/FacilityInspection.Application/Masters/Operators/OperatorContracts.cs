using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Operators;

namespace FacilityInspection.Application.Masters.Operators;

/// <param name="Role">Identity Roles を正本として集約した表示用ロール。</param>
public sealed record OperatorDto(
    Guid Id,
    string LoginId,
    string DisplayName,
    OperatorRole? Role,
    bool IsActive,
    bool IsLockedOut,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

/// <summary>管理者による担当者発行（DEC-06 初期案：管理者発行のみ）。</summary>
public sealed record CreateOperatorRequest(string LoginId, string DisplayName, OperatorRole Role, string Password);

public sealed record UpdateOperatorRequest(string DisplayName, OperatorRole Role);

public sealed record ResetPasswordRequest(string NewPassword);

public sealed class OperatorQuery : ListQuery
{
    public OperatorRole? Role { get; init; }

    /// <summary>ログインID・表示名の部分一致。</summary>
    public string? Q { get; init; }

    public bool IncludeInactive { get; init; }
}

public static class OperatorSorts
{
    public static readonly IReadOnlySet<string> Allowed = new HashSet<string> { "loginId", "displayName", "lastLoginDesc" };
    public const string Default = "loginId";
}
