using System.Net;
using System.Text;
using FacilityInspection.Client.Api;

namespace FacilityInspection.Client.Tests;

/// <summary>HTTP を送らずに応答を返す。送られた要求を記録する。</summary>
internal sealed class FakeHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(HttpMethod Method, string Url, string? Csrf, string? Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        request.Headers.TryGetValues("X-CSRF-TOKEN", out var csrf);
        Requests.Add((request.Method, request.RequestUri!.ToString(), csrf?.FirstOrDefault(), body));
        return respond(request, body);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json, string contentType = "application/json")
        => new(status) { Content = new StringContent(json, Encoding.UTF8, contentType) };
}

public class ApiClientTests
{
    private const string MeJson = """{"operatorId":"6f9619ff-8b86-d011-b42d-00cf4fc964ff","loginId":"admin","displayName":"管理 太郎","role":"MaintenanceManager"}""";

    [Fact]
    public async Task Login_FetchesCsrfFirst_AndSendsHeader()
    {
        var csrfCount = 0;
        var handler = new FakeHandler((req, _) => req.RequestUri!.AbsolutePath switch
        {
            "/api/v1/auth/csrf" => FakeHandler.Json(HttpStatusCode.OK, $$"""{"token":"t{{++csrfCount}}","headerName":"X-CSRF-TOKEN"}"""),
            "/api/v1/auth/login" => FakeHandler.Json(HttpStatusCode.OK, MeJson),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        using var api = new ApiClient(new Uri("http://localhost:5080"), handler);

        var me = await api.Auth.LoginAsync("admin", "pw");

        Assert.Equal(Role.MaintenanceManager, me.Role);
        Assert.Equal("管理 太郎", me.DisplayName);
        var login = handler.Requests.Single(r => r.Url.EndsWith("/auth/login"));
        Assert.Equal("t1", login.Csrf);
        Assert.Contains("\"loginId\":\"admin\"", login.Body);
    }

    [Fact]
    public async Task CsrfInvalid_RetriesOnceWithFreshToken()
    {
        var csrfCount = 0;
        var saves = 0;
        var handler = new FakeHandler((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf")
            {
                return FakeHandler.Json(HttpStatusCode.OK, $$"""{"token":"t{{++csrfCount}}","headerName":"X-CSRF-TOKEN"}""");
            }

            return ++saves == 1
                ? FakeHandler.Json(HttpStatusCode.BadRequest, """{"status":400,"code":"csrf_invalid","detail":"CSRF トークンが無効です。"}""", "application/problem+json")
                : FakeHandler.Json(HttpStatusCode.OK, """{"inspectionId":"6f9619ff-8b86-d011-b42d-00cf4fc964ff","status":"Completed","revision":4,"savedAtUtc":"2026-12-15T00:00:00Z"}""");
        });
        using var api = new ApiClient(new Uri("http://localhost:5080/"), handler);

        var state = await api.Inspections.CompleteAsync(Guid.NewGuid(), 3);

        Assert.Equal(InspectionStatus.Completed, state.Status);
        Assert.Equal(4, state.Revision);
        var posts = handler.Requests.Where(r => r.Method == HttpMethod.Post).ToList();
        Assert.Equal(new[] { "t1", "t2" }, posts.Select(p => p.Csrf).ToArray());
    }

    [Fact]
    public async Task ProblemDetails_AreParsed_WithFieldErrors()
    {
        var handler = new FakeHandler((req, _) => req.RequestUri!.AbsolutePath == "/api/v1/auth/csrf"
            ? FakeHandler.Json(HttpStatusCode.OK, """{"token":"t","headerName":"X-CSRF-TOKEN"}""")
            : FakeHandler.Json((HttpStatusCode)422, """{"status":422,"code":"validation_failed","detail":"入力内容を確認してください。","errors":{"$.name":["名称は必須です。"]},"traceId":"abc"}""", "application/problem+json"));
        using var api = new ApiClient(new Uri("http://localhost:5080/"), handler);

        var error = await Assert.ThrowsAsync<ApiError>(() => api.Sites.CreateAsync("A", "", null));

        Assert.Equal(422, error.Status);
        Assert.Equal("validation_failed", error.Code);
        Assert.Equal("名称は必須です。", error.FieldError("name"));
        Assert.Equal("入力内容を確認してください。", ErrorMessages.For(error));
        Assert.Equal("abc", error.TraceId);
    }

    [Fact]
    public async Task Unauthorized_RaisesSessionExpired_ExceptForAuthEndpoints()
    {
        var handler = new FakeHandler((_, _) => FakeHandler.Json(HttpStatusCode.Unauthorized, """{"status":401,"code":"unauthenticated","detail":"ログインが必要です。"}"""));
        using var api = new ApiClient(new Uri("http://localhost:5080/"), handler);
        var expired = 0;
        api.SessionExpired += (_, _) => expired++;

        await Assert.ThrowsAsync<ApiError>(() => api.Dashboard.GetAsync());
        Assert.Equal(1, expired);

        await Assert.ThrowsAsync<ApiError>(() => api.Auth.MeAsync());
        Assert.Equal(1, expired);
    }

    [Fact]
    public async Task Query_OmitsEmptyValues_AndUsesEnumNamesAndDates()
    {
        var handler = new FakeHandler((_, _) => FakeHandler.Json(HttpStatusCode.OK, """{"items":[],"page":1,"pageSize":5,"totalCount":0,"sort":"dateDesc"}"""));
        using var api = new ApiClient(new Uri("https://example.com/facility"), handler);

        await api.Inspections.SearchAsync(new InspectionSearch(Status: InspectionStatus.Returned, From: new DateOnly(2026, 1, 2), Page: 1, PageSize: 5, Sort: "dateDesc"));

        Assert.Equal("https://example.com/facility/api/v1/inspections?status=Returned&from=2026-01-02&page=1&pageSize=5&sort=dateDesc", handler.Requests.Single().Url);
    }

    [Fact]
    public async Task NetworkFailure_BecomesNetworkError()
    {
        var handler = new FakeHandler((_, _) => throw new HttpRequestException("refused"));
        using var api = new ApiClient(new Uri("http://localhost:5080/"), handler);

        var error = await Assert.ThrowsAsync<ApiError>(() => api.Dashboard.GetAsync());

        Assert.Equal(0, error.Status);
        Assert.Equal(ErrorCodes.NetworkError, error.Code);
    }

    [Theory]
    [InlineData("localhost:5080", "https://localhost:5080/")]
    [InlineData("http://localhost:5080", "http://localhost:5080/")]
    [InlineData("https://facility.example.com/app?x=1", "https://facility.example.com/app/")]
    public void TryParseServerUrl(string input, string expected)
    {
        Assert.True(ApiClient.TryParseServerUrl(input, out var uri));
        Assert.Equal(expected, uri.ToString());
    }

    [Fact]
    public void TryParseServerUrl_RejectsOtherSchemes() => Assert.False(ApiClient.TryParseServerUrl("ftp://x", out _));
}
