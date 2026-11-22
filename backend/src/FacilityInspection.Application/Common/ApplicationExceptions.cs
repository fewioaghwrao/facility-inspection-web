namespace FacilityInspection.Application.Common;

/// <summary>Application 層の例外。API で ProblemDetails に変換する（詳細設計書 7.4）。</summary>
public abstract class ApplicationExceptionBase : Exception
{
    protected ApplicationExceptionBase(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>404。担当外の点検も情報秘匿のため 404 にする。</summary>
public sealed class NotFoundException : ApplicationExceptionBase
{
    public NotFoundException(string resource)
        : base(ErrorCodes.NotFound, $"{resource} が見つかりません。")
    {
    }
}

/// <summary>403。</summary>
public sealed class ForbiddenException : ApplicationExceptionBase
{
    public ForbiddenException(string message = "この操作を行う権限がありません。")
        : base(ErrorCodes.Forbidden, message)
    {
    }
}

/// <summary>409。</summary>
public sealed class ConflictException : ApplicationExceptionBase
{
    public ConflictException(string code, string message)
        : base(code, message)
    {
    }
}

/// <summary>422。フィールド単位のエラーを持てる。</summary>
public sealed class RequestValidationException : ApplicationExceptionBase
{
    public RequestValidationException(
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null,
        string code = ErrorCodes.ValidationFailed)
        : base(code, message)
    {
        Errors = errors ?? new Dictionary<string, string[]>();
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

public static class ErrorCodes
{
    public const string InvalidRequest = "invalid_request";
    public const string Unauthenticated = "unauthenticated";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string StaleRevision = "stale_revision";
    public const string ScheduleDuplicate = "schedule_duplicate";
    public const string InvalidTransition = "invalid_transition";
    public const string UniqueViolation = "unique_violation";
    public const string ValidationFailed = "validation_failed";
    public const string ReferenceInvalid = "reference_invalid";
    public const string PhotoTooLarge = "photo_too_large";
    public const string RateLimited = "rate_limited";
    public const string CsrfInvalid = "csrf_invalid";
    public const string InternalError = "internal_error";
}

/// <summary>413（写真のサイズ超過など）。</summary>
public sealed class PayloadTooLargeException : ApplicationExceptionBase
{
    public PayloadTooLargeException(string message)
        : base(ErrorCodes.PhotoTooLarge, message)
    {
    }
}
