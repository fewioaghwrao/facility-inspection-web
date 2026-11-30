using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// サーバー側のセッション（詳細設計書 10 章、API-20～23）。
/// ログアウトしたセッションの Cookie は、写し取られていても以後は使えない。ほかの端末のセッションには影響しない。
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SessionApiTests(ApiFixture api)
{
    private const string Password = "initial-pass-01";
    private const string SessionProvider = "fi:session";

    [Fact] // API-20：ログアウト前に写し取った Cookie は、ログアウト後は参照も更新も 401
    public async Task Api20_a_copied_cookie_is_rejected_after_logout()
    {
        var (_, loginId) = await CreateOperatorAsync();
        using var device = new CookieDevice(api.Factory);
        Assert.Equal(HttpStatusCode.OK, (await device.LoginAsync(loginId, Password)).StatusCode);
        var stolen = device.Cookie("fi.auth");
        Assert.False(string.IsNullOrEmpty(stolen));

        // 写しでもログアウトまでは使える（＝検証が写しを正しく再現できている）
        using var attacker = new CookieDevice(api.Factory);
        attacker.SetCookie("fi.auth", stolen!);
        Assert.Equal(HttpStatusCode.OK, (await attacker.GetAsync("/api/v1/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await device.PostAsync("/api/v1/auth/logout")).StatusCode);

        await AssertProblemAsync(await attacker.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await AssertProblemAsync(await attacker.GetAsync("/api/v1/schedules?pageSize=1"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await AssertProblemAsync(
            await attacker.PostAsync("/api/v1/auth/logout"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }

    [Fact] // API-21：同じ担当者のほかの端末は、片方がログアウトしてもログインしたまま
    public async Task Api21_logout_ends_only_that_session()
    {
        var (_, loginId) = await CreateOperatorAsync();
        var phone = await api.LoginAsync(loginId, Password);
        var tablet = await api.LoginAsync(loginId, Password);

        Assert.Equal(HttpStatusCode.NoContent, (await phone.PostAsync("/api/v1/auth/logout")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tablet.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact] // API-22：SecurityStamp の再確認（本番 1分ごと）でチケットが作り直されても、セッションは続く
    public async Task Api22_session_survives_security_stamp_refresh()
    {
        await using var factory = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        var (_, loginId) = await CreateOperatorAsync();
        var device = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(device, loginId, Password)).StatusCode);

        for (var i = 0; i < 3; i++)
        {
            await Task.Delay(20); // 確認間隔 0 を確実に超える
            Assert.Equal(HttpStatusCode.OK, (await device.GetAsync("/api/v1/auth/me")).StatusCode);
        }

        // 作り直されたチケットでもログアウトできる
        Assert.Equal(HttpStatusCode.NoContent, (await device.PostAsync("/api/v1/auth/logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact] // API-23：ログアウトせずに期限が切れたセッションの記録は、次のログインで片付ける。ログアウトした分は即時に消える
    public async Task Api23_session_records_do_not_pile_up()
    {
        var clock = new ShiftableTimeProvider();
        await using var factory = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(clock)));
        var expireMinutes = factory.Services.GetRequiredService<IConfiguration>().GetValue("Authentication:ExpireMinutes", 480);
        var (op, loginId) = await CreateOperatorAsync();
        var userId = await AuthUserIdAsync(op.Id);

        var forgotten = TestScenario.Session(factory); // ログアウトせずに放置
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(forgotten, loginId, Password)).StatusCode);
        var loggedOut = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(loggedOut, loginId, Password)).StatusCode);
        Assert.Equal(2, await SessionCountAsync(userId));

        Assert.Equal(HttpStatusCode.NoContent, (await loggedOut.PostAsync("/api/v1/auth/logout")).StatusCode);
        Assert.Equal(1, await SessionCountAsync(userId));

        // 期限（＋最終利用時刻の更新間隔）を過ぎてから入り直すと、放置した分は消え、新しい1件だけになる
        clock.Offset = TimeSpan.FromMinutes(expireMinutes + 6);
        var next = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(next, loginId, Password)).StatusCode);
        Assert.Equal(1, await SessionCountAsync(userId));
        Assert.Equal(HttpStatusCode.Unauthorized, (await forgotten.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await next.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    private async Task<(OperatorDto Operator, string LoginId)> CreateOperatorAsync()
    {
        var admin = await api.LoginAsync("admin");
        var loginId = "sess-" + Guid.NewGuid().ToString("N")[..10];
        var op = await ReadAsync<OperatorDto>(
            await admin.PostAsync("/api/v1/operators", new { loginId, displayName = "セッション確認", role = "Inspector", password = Password }),
            HttpStatusCode.Created);
        return (op, loginId);
    }

    private async Task<Guid> AuthUserIdAsync(Guid operatorId)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        return await db.Operators.Where(o => o.Id == operatorId).Select(o => o.AuthUserId).SingleAsync();
    }

    private async Task<int> SessionCountAsync(Guid userId)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        return await db.UserTokens.CountAsync(t => t.UserId == userId && t.LoginProvider == SessionProvider);
    }

    private sealed class ShiftableTimeProvider : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }

    /// <summary>
    /// Cookie を手で管理する端末。Cookie の値を取り出して別の端末に写せる（盗まれた Cookie の再送の再現）。
    /// 状態を変えるリクエストには、その時点の Cookie で取った CSRF トークンを付ける。
    /// </summary>
    private sealed class CookieDevice(WebApplicationFactory<Program> factory) : IDisposable
    {
        private readonly HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        private readonly Dictionary<string, string> cookies = new(StringComparer.Ordinal);

        public string? Cookie(string name) => cookies.GetValueOrDefault(name);

        public void SetCookie(string name, string value) => cookies[name] = value;

        public Task<HttpResponseMessage> LoginAsync(string loginId, string password)
            => PostAsync("/api/v1/auth/login", new { loginId, password });

        public Task<HttpResponseMessage> GetAsync(string url) => SendAsync(HttpMethod.Get, url, null);

        public async Task<HttpResponseMessage> PostAsync(string url, object? body = null)
        {
            using var csrf = await SendAsync(HttpMethod.Get, "/api/v1/auth/csrf", null);
            using var doc = JsonDocument.Parse(await csrf.Content.ReadAsStringAsync());
            var token = csrf.IsSuccessStatusCode ? doc.RootElement.GetProperty("token").GetString() : null;
            return await SendAsync(HttpMethod.Post, url, body, token);
        }

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body, string? csrfToken = null)
        {
            using var request = new HttpRequestMessage(method, url);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
            }

            if (csrfToken is not null)
            {
                request.Headers.Add("X-CSRF-TOKEN", csrfToken);
            }

            if (cookies.Count > 0)
            {
                request.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => $"{c.Key}={c.Value}")));
            }

            var response = await client.SendAsync(request);
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var header in setCookies)
                {
                    var pair = header.Split(';', 2)[0];
                    var eq = pair.IndexOf('=');
                    var name = pair[..eq];
                    var value = pair[(eq + 1)..];
                    // 削除（期限切れ・空）の指示なら手元からも消す
                    if (value.Length == 0 || header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
                    {
                        cookies.Remove(name);
                    }
                    else
                    {
                        cookies[name] = value;
                    }
                }
            }

            return response;
        }

        public void Dispose() => client.Dispose();
    }
}
