using FacilityInspection.Api.Errors;
using FacilityInspection.Application.Common;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FacilityInspection.Api.Security;

/// <summary>CSRF 検証を省略する（原則使わない。外部 Webhook 等の例外用）。</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SkipCsrfAttribute : Attribute
{
}

/// <summary>
/// Cookie 認証なので JSON API でも状態変更（POST/PUT/PATCH/DELETE）に Antiforgery トークンを要求する。
/// ログイン・ログアウトも対象（詳細設計書 10.2）。トークンは GET /api/v1/auth/csrf で取得し X-CSRF-TOKEN ヘッダーで送る。
/// </summary>
public sealed class CsrfValidationFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public const string HeaderName = "X-CSRF-TOKEN";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method))
        {
            return;
        }

        if (context.ActionDescriptor.EndpointMetadata.OfType<SkipCsrfAttribute>().Any())
        {
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = ApiProblem.Result(
                context.HttpContext,
                StatusCodes.Status400BadRequest,
                ErrorCodes.CsrfInvalid,
                "CSRF トークンが無効です。GET /api/v1/auth/csrf で再取得してください。");
        }
    }
}
