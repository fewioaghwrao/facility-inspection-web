using System.Diagnostics;
using FacilityInspection.Api.Middleware;
using FacilityInspection.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace FacilityInspection.Api.Errors;

/// <summary>application/problem+json の組み立て。拡張に code と traceId を必ず含める（詳細設計書 7.4）。</summary>
public static class ApiProblem
{
    public static ProblemDetails Create(
        HttpContext context,
        int status,
        string code,
        string detail,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = errors is { Count: > 0 }
            ? new ValidationProblemDetails(errors.ToDictionary(e => e.Key, e => e.Value))
            : new ProblemDetails();
        problem.Status = status;
        problem.Title = TitleFor(status);
        problem.Detail = detail;
        problem.Instance = context.Request.Path;
        problem.Extensions["code"] = code;
        Enrich(context, problem);
        return problem;
    }

    public static ObjectResult Result(HttpContext context, int status, string code, string detail)
        => new(Create(context, status, code, detail))
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };

    public static async Task WriteAsync(HttpContext context, int status, string code, string detail)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = status;
        var problem = Create(context, status, code, detail);
        await context.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, contentType: "application/problem+json");
    }

    /// <summary>ProblemDetailsOptions.CustomizeProblemDetails からも呼ぶ。</summary>
    public static void Enrich(HttpContext context, ProblemDetails problem)
    {
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        if (CorrelationIdMiddleware.Get(context) is { } cid)
        {
            problem.Extensions["correlationId"] = cid;
        }

        if (!problem.Extensions.ContainsKey("code"))
        {
            problem.Extensions["code"] = DefaultCode(problem.Status);
        }
    }

    public static string DefaultCode(int? status) => status switch
    {
        400 => ErrorCodes.InvalidRequest,
        401 => ErrorCodes.Unauthenticated,
        403 => ErrorCodes.Forbidden,
        404 => ErrorCodes.NotFound,
        413 => ErrorCodes.PhotoTooLarge,
        422 => ErrorCodes.ValidationFailed,
        429 => ErrorCodes.RateLimited,
        _ => ErrorCodes.InternalError,
    };

    private static string TitleFor(int status) => status switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        413 => "Payload Too Large",
        422 => "Unprocessable Entity",
        429 => "Too Many Requests",
        _ => "Internal Server Error",
    };
}
