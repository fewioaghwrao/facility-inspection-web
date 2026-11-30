using System.Security.Claims;
using FacilityInspection.Api.Contracts;
using FacilityInspection.Api.Errors;
using FacilityInspection.Api.Security;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Infrastructure.Identity;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    InspectionDbContext db,
    IAntiforgery antiforgery,
    IAuditWriter audit,
    IClock clock,
    ICurrentUser currentUser,
    AuthSessionStore sessions) : ControllerBase
{
    // 利用者の存在・状態を推測させない共通メッセージ（要件定義書 5.5）
    private const string LoginFailedMessage = "ログインIDまたはパスワードが正しくありません。";

    /// <summary>CSRF トークンを発行する。ログイン前・ログイン直後（ユーザーに紐づくため再取得が必要）に呼ぶ。</summary>
    [HttpGet("csrf")]
    [AllowAnonymous]
    public ActionResult<CsrfTokenResponse> GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        return new CsrfTokenResponse(tokens.RequestToken!, CsrfValidationFilter.HeaderName);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByNameAsync(request.LoginId.Trim());
        var op = user is null
            ? null
            : await db.Operators.SingleOrDefaultAsync(o => o.AuthUserId == user.Id, ct);

        // 無効な担当者は認証不可（WEB-COM-001）。パスワード検証前に弾いても、応答は同じにする
        if (user is null || op is null || !op.IsActive)
        {
            await audit.WriteIndependentAsync(AuditActionType.LoginFailed, AuditEntityType.Operator, op?.Id, succeeded: false, cancellationToken: ct);
            return LoginFailed();
        }

        // パスワード・ロックアウトの確認（失敗回数の加算と成功時のリセットを含む）。Cookie の発行はセッションを記録してから行う
        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            var reason = result.IsLockedOut ? "locked_out" : result.IsNotAllowed ? "not_allowed" : null;
            await audit.WriteIndependentAsync(AuditActionType.LoginFailed, AuditEntityType.Operator, op.Id, succeeded: false, reason: reason, operatorId: op.Id, cancellationToken: ct);
            return LoginFailed();
        }

        var sessionId = await sessions.CreateAsync(user.Id, ct);
        op.RecordLogin(clock.UtcNow);
        audit.Add(AuditActionType.Login, AuditEntityType.Operator, op.Id, operatorId: op.Id);
        await db.SaveChangesAsync(ct);

        // ブラウザを閉じると消える Cookie（isPersistent=false）。セッションIDは暗号化されたチケットの中に入る
        var properties = new AuthenticationProperties { IsPersistent = false };
        properties.Items[AuthSessionStore.PropertyKey] = sessionId;
        await signInManager.SignInAsync(user, properties, authenticationMethod: "pwd");

        var roles = await userManager.GetRolesAsync(user);
        return Ok(new MeResponse(op.Id, user.UserName!, op.DisplayName, PickRole(roles)));
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var operatorId = currentUser.OperatorId;

        // サーバー側のセッションを消す。以後、この Cookie の写しが送られてきても 401 になる
        var auth = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (currentUser.AuthUserId is { } userId)
        {
            await sessions.RevokeAsync(userId, AuthSessionStore.SessionIdOf(auth.Properties), ct);
        }

        await signInManager.SignOutAsync();
        audit.Add(AuditActionType.Logout, AuditEntityType.Operator, operatorId, operatorId: operatorId);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("me")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<MeResponse> Me()
    {
        if (currentUser.OperatorId is not { } operatorId)
        {
            return ApiProblem.Result(HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.Unauthenticated, "担当者情報がありません。");
        }

        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        return new MeResponse(
            operatorId,
            User.Identity!.Name ?? string.Empty,
            currentUser.DisplayName ?? string.Empty,
            PickRole(roles));
    }

    private ObjectResult LoginFailed()
        => ApiProblem.Result(HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.Unauthenticated, LoginFailedMessage);

    private static string? PickRole(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet(StringComparer.Ordinal);
        return set.Contains(RoleNames.MaintenanceManager) ? RoleNames.MaintenanceManager
            : set.Contains(RoleNames.Inspector) ? RoleNames.Inspector
            : null;
    }
}
