namespace FacilityInspection.Application.Abstractions;

/// <summary>
/// 認証主体（ASP.NET Core Identity）の操作。ロールの正本は Identity Roles（詳細設計書 6.9）。
/// 失敗（パスワードポリシー違反など）は RequestValidationException を投げる。
/// </summary>
public interface IIdentityService
{
    Task<bool> LoginIdExistsAsync(string loginId, CancellationToken cancellationToken = default);

    /// <returns>作成した認証ユーザーID</returns>
    Task<Guid> CreateUserAsync(string loginId, string password, string roleName, CancellationToken cancellationToken = default);

    Task<string?> GetRoleAsync(Guid authUserId, CancellationToken cancellationToken = default);

    /// <summary>ロールを1つに置き換え、SecurityStamp を更新して既存セッションへ反映させる。</summary>
    Task ChangeRoleAsync(Guid authUserId, string roleName, CancellationToken cancellationToken = default);

    /// <summary>管理者によるパスワード再設定。ロックアウトも解除する。</summary>
    Task ResetPasswordAsync(Guid authUserId, string newPassword, CancellationToken cancellationToken = default);

    /// <summary>SecurityStamp を更新し、既存の Cookie を次回検証時に無効にする。</summary>
    Task InvalidateSessionsAsync(Guid authUserId, CancellationToken cancellationToken = default);
}
