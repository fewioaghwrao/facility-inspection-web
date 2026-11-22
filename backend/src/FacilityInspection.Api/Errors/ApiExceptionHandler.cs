using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Common;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace FacilityInspection.Api.Errors;

/// <summary>例外 → HTTP の対応表（詳細設計書 7.4 / 13.1）。内部情報（SQL・スタックトレース）は返さない。</summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, detail, errors) = Map(exception);

        if (status >= 500)
        {
            logger.LogError(exception, "Unhandled exception");
        }
        else
        {
            logger.LogInformation("Request failed with {Status} {Code}: {Message}", status, code, exception.Message);
        }

        httpContext.Response.StatusCode = status;
        var problem = ApiProblem.Create(httpContext, status, code, detail, errors);
        await httpContext.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, contentType: "application/problem+json", cancellationToken);
        return true;
    }

    private static (int Status, string Code, string Detail, IReadOnlyDictionary<string, string[]>? Errors) Map(Exception exception)
        => exception switch
        {
            NotFoundException e => (404, e.Code, e.Message, null),
            ForbiddenException e => (403, e.Code, e.Message, null),
            ConflictException e => (409, e.Code, e.Message, null),
            RequestValidationException e => (422, e.Code, e.Message, e.Errors),
            PayloadTooLargeException e => (413, e.Code, e.Message, null),
            StaleRevisionException e => (409, ErrorCodes.StaleRevision, e.Message, null),
            InvalidStateTransitionException e => (409, ErrorCodes.InvalidTransition, e.Message, null),
            DomainException { Code: DomainErrorCodes.TemplateLocked or DomainErrorCodes.ScheduleLocked } e => (409, e.Code, e.Message, null),
            DomainException { Code: DomainErrorCodes.NotAssigned } => (404, ErrorCodes.NotFound, "対象が見つかりません。", null),
            DomainException e => (422, e.Code, e.Message, null),
            DbUpdateConcurrencyException => (409, ErrorCodes.StaleRevision, "他の端末で更新されています。再読込してください。", null),
            DbUpdateException e => MapDbUpdate(e),
            BadHttpRequestException { StatusCode: 413 } => (413, ErrorCodes.PhotoTooLarge, "リクエストが大きすぎます。", null),
            BadHttpRequestException e => (e.StatusCode, ApiProblem.DefaultCode(e.StatusCode), "リクエストが不正です。", null),
            // multipart の長さ上限超過など（フォーム読み取り時）
            InvalidDataException e when e.Message.Contains("limit", StringComparison.OrdinalIgnoreCase)
                => (413, ErrorCodes.PhotoTooLarge, "リクエストが大きすぎます。", null),
            InvalidDataException => (400, ErrorCodes.InvalidRequest, "リクエストの形式が不正です。", null),
            _ => (500, ErrorCodes.InternalError, "予期しないエラーが発生しました。", null),
        };

    private static (int, string, string, IReadOnlyDictionary<string, string[]>?) MapDbUpdate(DbUpdateException e)
    {
        var (kind, constraint) = PostgresErrorClassifier.Classify(e);
        return kind switch
        {
            DbErrorKind.UniqueViolation when constraint == "ux_schedules_equipment_date_active"
                => (409, ErrorCodes.ScheduleDuplicate, "同じ設備・同じ日の予定が既に登録されています。", null),
            // 同じ点検を別端末が同時に開始した（実績・結果の二重作成を UNIQUE が防いだ）
            DbErrorKind.UniqueViolation when constraint is "ux_inspections_schedule" or "ux_results_inspection_item"
                => (409, ErrorCodes.StaleRevision, "他の端末で更新されています。再読込してください。", null),
            DbErrorKind.UniqueViolation => (409, ErrorCodes.UniqueViolation, "同じ値が既に登録されています。", null),
            DbErrorKind.ForeignKeyViolation => (422, ErrorCodes.ReferenceInvalid, "参照先のデータが存在しないか、参照中のため変更できません。", null),
            DbErrorKind.CheckViolation => (422, ErrorCodes.ValidationFailed, "入力値が制約を満たしていません。", null),
            _ => (500, ErrorCodes.InternalError, "予期しないエラーが発生しました。", null),
        };
    }
}
