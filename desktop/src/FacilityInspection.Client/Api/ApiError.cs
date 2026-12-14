using System.Text.Json;

namespace FacilityInspection.Client.Api;

/// <summary>
/// API のエラー（application/problem+json を解釈したもの）。status=0 は通信エラー。
/// frontend/lib/api/errors.ts の ApiError と同じ考え方：機械可読な <see cref="Code"/> で分岐し、表示文言はサーバーの detail を優先する。
/// </summary>
public sealed class ApiError : Exception
{
    public ApiError(int status, string code, string? detail = null, IReadOnlyDictionary<string, string[]>? fieldErrors = null, string? traceId = null, Exception? inner = null)
        : base(detail ?? $"HTTP {status}", inner)
    {
        Status = status;
        Code = code;
        Detail = detail;
        FieldErrors = fieldErrors ?? new Dictionary<string, string[]>();
        TraceId = traceId;
    }

    public int Status { get; }

    public string Code { get; }

    /// <summary>サーバーが返した利用者向けの説明（日本語）。</summary>
    public string? Detail { get; }

    /// <summary>項目別のエラー（ValidationProblemDetails の errors）。</summary>
    public IReadOnlyDictionary<string, string[]> FieldErrors { get; }

    public string? TraceId { get; }

    public bool IsStale => Code == ErrorCodes.StaleRevision;

    /// <summary>項目別のエラーを取り出す。キーの大文字小文字と先頭の "$." は区別しない。</summary>
    public string? FieldError(string field)
    {
        foreach (var (key, messages) in FieldErrors)
        {
            var normalized = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
            if (string.Equals(normalized, field, StringComparison.OrdinalIgnoreCase))
            {
                return string.Join(" ", messages);
            }
        }

        return null;
    }

    /// <summary>problem+json の本文から作る。本文が JSON でない（プロキシのエラーなど）ときは状態コードだけで作る。</summary>
    public static ApiError FromResponse(int status, string? body)
    {
        string? code = null, detail = null, title = null, traceId = null;
        Dictionary<string, string[]>? errors = null;
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    code = GetString(root, "code");
                    detail = GetString(root, "detail");
                    title = GetString(root, "title");
                    traceId = GetString(root, "traceId");
                    if (root.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Object)
                    {
                        errors = new Dictionary<string, string[]>();
                        foreach (var p in e.EnumerateObject())
                        {
                            errors[p.Name] = p.Value.ValueKind == JsonValueKind.Array
                                ? p.Value.EnumerateArray().Select(x => x.ToString()).ToArray()
                                : [p.Value.ToString()];
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // 本文が JSON でない
            }
        }

        code ??= status switch
        {
            401 => ErrorCodes.Unauthenticated,
            403 => ErrorCodes.Forbidden,
            404 => ErrorCodes.NotFound,
            >= 500 => ErrorCodes.InternalError,
            _ => "unknown",
        };
        return new ApiError(status, code, detail ?? title, errors, traceId);
    }

    private static string? GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

public static class ErrorCodes
{
    public const string Unauthenticated = "unauthenticated";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string StaleRevision = "stale_revision";
    public const string InvalidTransition = "invalid_transition";
    public const string ValidationFailed = "validation_failed";
    public const string RateLimited = "rate_limited";
    public const string PhotoTooLarge = "photo_too_large";
    public const string CsrfInvalid = "csrf_invalid";
    public const string NetworkError = "network_error";
    public const string InternalError = "internal_error";
}

/// <summary>機械可読な code から利用者向けの文言を決める。サーバーの detail（日本語）があればそれを優先する。</summary>
public static class ErrorMessages
{
    private static readonly Dictionary<string, string> Fallback = new()
    {
        [ErrorCodes.Unauthenticated] = "ログインが必要です。",
        [ErrorCodes.Forbidden] = "この操作を行う権限がありません。",
        [ErrorCodes.NotFound] = "対象が見つかりません。",
        [ErrorCodes.StaleRevision] = "他の端末で更新されています。最新の内容を読み込んでから操作してください。",
        [ErrorCodes.InvalidTransition] = "現在の状態ではこの操作はできません。",
        [ErrorCodes.ValidationFailed] = "入力内容を確認してください。",
        [ErrorCodes.RateLimited] = "試行回数が多すぎます。しばらく待ってから再試行してください。",
        [ErrorCodes.PhotoTooLarge] = "写真のサイズが大きすぎます。",
        [ErrorCodes.NetworkError] = "サーバーに接続できません。接続先とネットワークを確認してください。",
        [ErrorCodes.InternalError] = "サーバーでエラーが発生しました。時間をおいて再試行してください。",
    };

    public static string For(Exception? error)
    {
        if (error is ApiError api)
        {
            if (!string.IsNullOrWhiteSpace(api.Detail) && api.Status != 0)
            {
                return api.Detail!;
            }

            return Fallback.TryGetValue(api.Code, out var text) ? text : $"エラーが発生しました（{api.Status}）。";
        }

        return error is null ? Fallback[ErrorCodes.NetworkError] : $"予期しないエラーが発生しました：{error.Message}";
    }
}
