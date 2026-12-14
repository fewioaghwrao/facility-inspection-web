using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FacilityInspection.Client.Api;

/// <summary>
/// API クライアント。ブラウザ版と同じく Cookie 認証＋ CSRF（X-CSRF-TOKEN）で動くので、バックエンドの変更は要らない。
/// - Cookie はメモリ上の <see cref="CookieContainer"/> だけに持つ（ブラウザの「閉じると消える Cookie」と同じ扱い）
/// - 状態変更（POST/PUT/PATCH/DELETE）の前に /auth/csrf でトークンを取得してキャッシュする
/// - トークンはユーザーに紐づくため、ログイン・ログアウト後は捨てる
/// - csrf_invalid が返ったら1回だけトークンを取り直して再送する
/// - ログイン以外で 401 が返ったら <see cref="SessionExpired"/> を通知する（画面はログインへ戻す）
/// </summary>
public sealed class ApiClient : IDisposable
{
    public const string ApiPrefix = "/api/v1";
    private const string CsrfHeader = "X-CSRF-TOKEN";

    public static readonly JsonSerializerOptions Json = CreateJsonOptions();

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _csrfLock = new(1, 1);
    private string? _csrfToken;

    public ApiClient(Uri baseAddress, HttpMessageHandler? handler = null)
    {
        BaseAddress = Normalize(baseAddress);
        if (handler is null)
        {
            Cookies = new CookieContainer();
            handler = new SocketsHttpHandler
            {
                CookieContainer = Cookies,
                UseCookies = true,
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            };
        }

        _http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = BaseAddress,
            Timeout = TimeSpan.FromSeconds(60),
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FacilityInspection.Desktop", "1.0"));

        Auth = new AuthApi(this);
        Schedules = new ScheduleApi(this);
        Inspections = new InspectionApi(this);
        Photos = new PhotoApi(this);
        Dashboard = new DashboardApi(this);
        Sites = new SiteApi(this);
        Locations = new LocationApi(this);
        Equipments = new EquipmentApi(this);
        Templates = new TemplateApi(this);
        Operators = new OperatorApi(this);
        Audit = new AuditApi(this);
    }

    /// <summary>サーバーのベース URL（例：https://facility.example.com/）。API は {BaseAddress}api/v1/... になる。</summary>
    public Uri BaseAddress { get; }

    public CookieContainer? Cookies { get; }

    /// <summary>ログイン以外の要求で 401（未認証・セッション切れ）が返った。</summary>
    public event EventHandler? SessionExpired;

    public AuthApi Auth { get; }
    public ScheduleApi Schedules { get; }
    public InspectionApi Inspections { get; }
    public PhotoApi Photos { get; }
    public DashboardApi Dashboard { get; }
    public SiteApi Sites { get; }
    public LocationApi Locations { get; }
    public EquipmentApi Equipments { get; }
    public TemplateApi Templates { get; }
    public OperatorApi Operators { get; }
    public AuditApi Audit { get; }

    public void ResetCsrfToken() => _csrfToken = null;

    /// <summary>入力された URL を「末尾スラッシュ付きのオリジン＋パス」にそろえる。</summary>
    public static Uri Normalize(Uri uri)
    {
        var text = uri.GetLeftPart(UriPartial.Path);
        if (!text.EndsWith('/'))
        {
            text += "/";
        }

        return new Uri(text);
    }

    /// <summary>利用者が入力した接続先を解釈する。スキームの省略は http とみなさない（https を付ける）。</summary>
    public static bool TryParseServerUrl(string? text, out Uri uri)
    {
        uri = null!;
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return false;
        }

        if (!t.Contains("://", StringComparison.Ordinal))
        {
            t = "https://" + t;
        }

        if (!Uri.TryCreate(t, UriKind.Absolute, out var parsed) || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        uri = Normalize(parsed);
        return true;
    }

    public static string BuildPath(string path, Query? query = null)
    {
        var qs = query?.ToString();
        // BaseAddress の配下に解決させるため、先頭のスラッシュは付けない
        return $"{ApiPrefix.TrimStart('/')}{path}{(string.IsNullOrEmpty(qs) ? string.Empty : "?" + qs)}";
    }

    internal Task<T> GetAsync<T>(string path, Query? query = null, CancellationToken ct = default)
        => SendAsync<T>(HttpMethod.Get, path, query, null, ct);

    internal Task<T> SendJsonAsync<T>(HttpMethod method, string path, object? body, Query? query = null, CancellationToken ct = default)
        => SendAsync<T>(method, path, query, body is null ? null : () => JsonContent.Create(body, body.GetType(), options: Json), ct);

    internal async Task<T> SendAsync<T>(HttpMethod method, string path, Query? query, Func<HttpContent>? content, CancellationToken ct)
    {
        var unsafeMethod = method != HttpMethod.Get && method != HttpMethod.Head;
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, BuildPath(path, query));
            request.Content = content?.Invoke();
            if (unsafeMethod)
            {
                request.Headers.Add(CsrfHeader, await GetCsrfTokenAsync(force: attempt > 0, ct).ConfigureAwait(false));
            }

            using var response = await SendRawAsync(request, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                if (typeof(T) == typeof(NoContent) || response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
                {
                    return default!;
                }

                var value = await response.Content.ReadFromJsonAsync<T>(Json, ct).ConfigureAwait(false);
                return value!;
            }

            var error = await ToErrorAsync(response, ct).ConfigureAwait(false);
            if (unsafeMethod && attempt == 0 && error.Code == ErrorCodes.CsrfInvalid)
            {
                continue;
            }

            if (error.Status == 401 && !path.StartsWith("/auth/", StringComparison.Ordinal))
            {
                SessionExpired?.Invoke(this, EventArgs.Empty);
            }

            throw error;
        }
    }

    /// <summary>認証付きの画像（/api/v1/photos/{id}/content）などのバイナリを取得する。contentUrl はサーバーが返した相対 URL。</summary>
    public async Task<byte[]> GetBytesAsync(string contentUrl, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, contentUrl.TrimStart('/'));
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        using var response = await SendRawAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var error = await ToErrorAsync(response, ct).ConfigureAwait(false);
            if (error.Status == 401)
            {
                SessionExpired?.Invoke(this, EventArgs.Empty);
            }

            throw error;
        }

        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            // 接続できない・タイムアウト（TaskCanceledException は HttpClient.Timeout）
            throw new ApiError(0, ErrorCodes.NetworkError, null, inner: e);
        }
    }

    private async Task<string> GetCsrfTokenAsync(bool force, CancellationToken ct)
    {
        if (force)
        {
            _csrfToken = null;
        }

        if (_csrfToken is { } cached)
        {
            return cached;
        }

        await _csrfLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_csrfToken is { } again)
            {
                return again;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, BuildPath("/auth/csrf"));
            using var response = await SendRawAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw await ToErrorAsync(response, ct).ConfigureAwait(false);
            }

            var body = await response.Content.ReadFromJsonAsync<CsrfToken>(Json, ct).ConfigureAwait(false);
            _csrfToken = body?.Token ?? throw new ApiError((int)response.StatusCode, "unknown", "CSRF トークンを取得できませんでした。");
            return _csrfToken;
        }
        finally
        {
            _csrfLock.Release();
        }
    }

    private static async Task<ApiError> ToErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        string? body = null;
        try
        {
            body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            // 本文を読めなくても状態コードで判断する
        }

        return ApiError.FromResponse((int)response.StatusCode, body);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        // サーバーは列挙型を文字列名（PascalCase）で返し、数値での受信を拒否する
        options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
        return options;
    }

    public void Dispose()
    {
        _http.Dispose();
        _csrfLock.Dispose();
    }
}

/// <summary>本文のない応答（204）。</summary>
public sealed class NoContent
{
}

/// <summary>クエリ文字列。null・空文字は送らない（ブラウザ版の buildUrl と同じ）。</summary>
public sealed class Query
{
    private readonly List<KeyValuePair<string, string>> _items = [];

    public Query Add(string key, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            _items.Add(new(key, value));
        }

        return this;
    }

    public Query Add(string key, int? value) => Add(key, value?.ToString(CultureInfo.InvariantCulture));

    public Query Add(string key, long? value) => Add(key, value?.ToString(CultureInfo.InvariantCulture));

    public Query Add(string key, bool? value) => Add(key, value is null ? null : value.Value ? "true" : "false");

    public Query Add(string key, Guid? value) => Add(key, value?.ToString());

    public Query Add(string key, DateOnly? value) => Add(key, value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public Query Add<TEnum>(string key, TEnum? value)
        where TEnum : struct, Enum
        => Add(key, value?.ToString());

    public override string ToString()
    {
        var sb = new StringBuilder();
        foreach (var (key, value) in _items)
        {
            if (sb.Length > 0)
            {
                sb.Append('&');
            }

            sb.Append(Uri.EscapeDataString(key)).Append('=').Append(Uri.EscapeDataString(value));
        }

        return sb.ToString();
    }
}
