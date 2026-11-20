namespace FacilityInspection.Domain.Common;

/// <summary>
/// 業務ルール違反。<see cref="Code"/> は API の ProblemDetails.code にそのまま使う機械可読な値。
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>許可されていない状態遷移（HTTP 409 invalid_transition）。</summary>
public sealed class InvalidStateTransitionException : DomainException
{
    public InvalidStateTransitionException(string message)
        : base(DomainErrorCodes.InvalidTransition, message)
    {
    }
}

/// <summary>古い Revision での更新（HTTP 409 stale_revision）。</summary>
public sealed class StaleRevisionException : DomainException
{
    public StaleRevisionException(long expected, long actual)
        : base(DomainErrorCodes.StaleRevision, $"Revision が一致しません（送信: {expected}, 現在: {actual}）。再読込してください。")
    {
        ExpectedRevision = expected;
        ActualRevision = actual;
    }

    public long ExpectedRevision { get; }

    public long ActualRevision { get; }
}

public static class DomainErrorCodes
{
    public const string InvalidTransition = "invalid_transition";
    public const string StaleRevision = "stale_revision";
    public const string ValidationFailed = "validation_failed";
    public const string InvalidId = "invalid_id";
    public const string TemplateLocked = "template_locked";
    public const string ScheduleLocked = "schedule_locked";
    public const string NotAssigned = "not_assigned";
}
