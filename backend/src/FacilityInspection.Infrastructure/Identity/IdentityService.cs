using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Infrastructure.Identity;

/// <summary>
/// UserManager は同じスコープの InspectionDbContext を使うため、Application が開始したトランザクションに参加する。
/// </summary>
public sealed class IdentityService(UserManager<ApplicationUser> userManager, InspectionDbContext db) : IIdentityService
{
    public async Task<bool> LoginIdExistsAsync(string loginId, CancellationToken cancellationToken = default)
        => await userManager.FindByNameAsync(loginId) is not null;

    public async Task<Guid> CreateUserAsync(string loginId, string password, string roleName, CancellationToken cancellationToken = default)
    {
        var user = new ApplicationUser { Id = Guid.CreateVersion7(), UserName = loginId };
        ThrowIfFailed(await userManager.CreateAsync(user, password ?? string.Empty));
        ThrowIfFailed(await userManager.AddToRoleAsync(user, roleName));
        return user.Id;
    }

    public async Task<string?> GetRoleAsync(Guid authUserId, CancellationToken cancellationToken = default)
        => await (
            from ur in db.UserRoles
            join r in db.Roles on ur.RoleId equals r.Id
            where ur.UserId == authUserId
            orderby r.Name
            select r.Name).FirstOrDefaultAsync(cancellationToken);

    public async Task ChangeRoleAsync(Guid authUserId, string roleName, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(authUserId);
        var current = await userManager.GetRolesAsync(user);
        if (current.Count > 0)
        {
            ThrowIfFailed(await userManager.RemoveFromRolesAsync(user, current));
        }

        ThrowIfFailed(await userManager.AddToRoleAsync(user, roleName));
        ThrowIfFailed(await userManager.UpdateSecurityStampAsync(user));
    }

    public async Task ResetPasswordAsync(Guid authUserId, string newPassword, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(authUserId);
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        // ResetPasswordAsync は SecurityStamp も更新する（既存セッションは次回検証で失効）
        ThrowIfFailed(await userManager.ResetPasswordAsync(user, token, newPassword ?? string.Empty));
        ThrowIfFailed(await userManager.SetLockoutEndDateAsync(user, null));
        ThrowIfFailed(await userManager.ResetAccessFailedCountAsync(user));
    }

    public async Task InvalidateSessionsAsync(Guid authUserId, CancellationToken cancellationToken = default)
        => ThrowIfFailed(await userManager.UpdateSecurityStampAsync(await FindAsync(authUserId)));

    private async Task<ApplicationUser> FindAsync(Guid authUserId)
        => await userManager.FindByIdAsync(authUserId.ToString()) ?? throw new NotFoundException("認証ユーザー");

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        var messages = result.Errors.Select(Translate).Distinct().ToArray();
        var field = result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal)) ? "password" : "loginId";
        throw new RequestValidationException(string.Join(" ", messages), new Dictionary<string, string[]> { [field] = messages });
    }

    /// <summary>Identity の既定メッセージ（英語）を画面向けの日本語にする。</summary>
    private static string Translate(IdentityError error) => error.Code switch
    {
        nameof(IdentityErrorDescriber.PasswordTooShort) => "パスワードが短すぎます（10文字以上）。",
        nameof(IdentityErrorDescriber.PasswordRequiresDigit) => "パスワードに数字を含めてください。",
        nameof(IdentityErrorDescriber.PasswordRequiresLower) => "パスワードに英小文字を含めてください。",
        nameof(IdentityErrorDescriber.PasswordRequiresUpper) => "パスワードに英大文字を含めてください。",
        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => "パスワードに記号を含めてください。",
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => "パスワードに異なる文字をもっと含めてください。",
        nameof(IdentityErrorDescriber.DuplicateUserName) => "このログインIDは既に使われています。",
        nameof(IdentityErrorDescriber.InvalidUserName) => "ログインIDに使えない文字が含まれています（英数字と - . _ @）。",
        nameof(IdentityErrorDescriber.InvalidToken) => "パスワード再設定に失敗しました。もう一度お試しください。",
        _ => error.Description,
    };
}
