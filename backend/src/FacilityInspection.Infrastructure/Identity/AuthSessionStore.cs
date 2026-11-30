using System.Globalization;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FacilityInspection.Infrastructure.Identity;

/// <summary>
/// ログインごとのセッションをサーバー側で持つ（詳細設計書 10 章）。
/// Cookie にはセッションIDだけを載せ（認証チケットのプロパティ）、毎リクエストで有効なセッションかを確かめる。
/// ログアウトで記録を消すので、ログアウト前に写し取られた Cookie もその時点で使えなくなる。
/// 記録は Identity の asp_net_user_tokens に置く（LoginProvider = "fi:session"、Name = セッションID、Value = 最終利用時刻）。
/// </summary>
public sealed class AuthSessionStore(
    InspectionDbContext db,
    TimeProvider timeProvider,
    IOptionsMonitor<CookieAuthenticationOptions> cookieOptions)
{
    /// <summary>認証チケットのプロパティに入れるセッションIDのキー</summary>
    public const string PropertyKey = "fi.sid";

    internal const string LoginProvider = "fi:session";

    /// <summary>最終利用時刻を書き直す間隔（毎リクエスト更新しない）</summary>
    internal static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 新しいセッションを追加する（保存は呼び出し側の SaveChanges）。
    /// 同じ利用者の期限切れのセッションの記録はここで片付ける。
    /// </summary>
    /// <returns>認証チケットのプロパティに入れるセッションID</returns>
    public async Task<string> CreateAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var staleBefore = now - cookieOptions.Get(IdentityConstants.ApplicationScheme).ExpireTimeSpan - TouchInterval;
        var existing = await db.UserTokens
            .Where(t => t.UserId == userId && t.LoginProvider == LoginProvider)
            .ToListAsync(cancellationToken);
        db.UserTokens.RemoveRange(existing.Where(t => ParseTime(t.Value) is not { } seen || seen < staleBefore));

        var sessionId = Guid.NewGuid().ToString("N");
        db.UserTokens.Add(new IdentityUserToken<Guid>
        {
            UserId = userId,
            LoginProvider = LoginProvider,
            Name = sessionId,
            Value = FormatTime(now),
        });
        return sessionId;
    }

    /// <summary>有効なセッションか。有効なら、間隔を空けて最終利用時刻を更新する。</summary>
    public async Task<bool> IsActiveAsync(Guid userId, string? sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(sessionId))
        {
            return false; // セッションIDのない Cookie（この仕組みより前に発行されたものなど）は受け付けない
        }

        var token = await db.UserTokens.AsNoTracking()
            .Where(t => t.UserId == userId && t.LoginProvider == LoginProvider && t.Name == sessionId)
            .Select(t => new { t.Value })
            .SingleOrDefaultAsync(cancellationToken);
        if (token is null)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        if (ParseTime(token.Value) is not { } seen || now - seen >= TouchInterval)
        {
            var value = FormatTime(now);
            await db.UserTokens
                .Where(t => t.UserId == userId && t.LoginProvider == LoginProvider && t.Name == sessionId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Value, value), cancellationToken);
        }

        return true;
    }

    /// <summary>セッションを終わらせる（ログアウト）。すでに無ければ何もしない。</summary>
    public Task RevokeAsync(Guid userId, string? sessionId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(sessionId)
            ? Task.CompletedTask
            : db.UserTokens
                .Where(t => t.UserId == userId && t.LoginProvider == LoginProvider && t.Name == sessionId)
                .ExecuteDeleteAsync(cancellationToken);

    /// <summary>認証チケットのプロパティからセッションIDを取り出す。</summary>
    public static string? SessionIdOf(AuthenticationProperties? properties)
    {
        if (properties is null)
        {
            return null;
        }

        return properties.Items.TryGetValue(PropertyKey, out var value) ? value : null;
    }

    private static string FormatTime(DateTimeOffset time) => time.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ParseTime(string? value)
        => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            ? time
            : null;
}
