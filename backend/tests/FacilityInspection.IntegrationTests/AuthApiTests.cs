using System.Net;
using System.Text.Json;
using FacilityInspection.Application.AuditLogs;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Domain.AuditLogs;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// 認証・セッション・CSRF・レート制限（要件定義書 5.5、詳細設計書 10 章、API-05・06・12～19）。期限切れ Cookie（API-04）は ReleaseGateTests。
/// 担当者はテストごとに新しく作り、デモユーザーのロック状態などに影響を与えない。
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuthApiTests(ApiFixture api)
{
    private const string Password = "initial-pass-01";

    [Fact] // 要件定義書 5.5：存在しない・パスワード違い・無効の区別がつかない
    public async Task Login_failures_all_look_the_same()
    {
        var (_, loginId) = await CreateOperatorAsync("Inspector");
        var responses = new[]
        {
            await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId = "no-such-" + Guid.NewGuid().ToString("N")[..8], password = Password }),
            await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId, password = "wrong-pass-99" }),
            await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId = "inspector9", password = ApiFixture.InspectorPassword }),
        };

        var details = new List<string?>();
        foreach (var response in responses)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, text);
            using var doc = JsonDocument.Parse(text);
            Assert.Equal(ErrorCodes.Unauthenticated, doc.RootElement.GetProperty("code").GetString());
            details.Add(doc.RootElement.GetProperty("detail").GetString());
        }

        Assert.Single(details.Distinct());
    }

    [Fact] // 5回失敗でロック → 正しいパスワードでも拒否 → 管理者のパスワード再設定で解除
    public async Task Five_failures_lock_the_account_until_password_reset()
    {
        var (op, loginId) = await CreateOperatorAsync("Inspector");
        for (var i = 0; i < 5; i++)
        {
            var failed = await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId, password = $"wrong-pass-{i:00}" });
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        var locked = await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId, password = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);

        var admin = await api.LoginAsync("admin");
        Assert.True((await admin.GetJsonAsync<OperatorDto>($"/api/v1/operators/{op.Id}")).IsLockedOut);

        var failures = await admin.GetJsonAsync<PagedResult<AuditLogDto>>(
            $"/api/v1/audit-logs?entityId={op.Id}&actionType=LoginFailed&pageSize=50");
        Assert.Equal(6, failures.TotalCount);
        Assert.Contains(failures.Items, x => x.Reason == "locked_out");

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsync($"/api/v1/operators/{op.Id}/password", new { newPassword = "changed-pass-02" })).StatusCode);
        Assert.False((await admin.GetJsonAsync<OperatorDto>($"/api/v1/operators/{op.Id}")).IsLockedOut);
        await api.LoginAsync(loginId, "changed-pass-02");
    }

    [Fact] // 成功するとロック前の失敗回数は数え直しになる
    public async Task Successful_login_resets_the_failure_count()
    {
        var (_, loginId) = await CreateOperatorAsync("Inspector");
        for (var i = 0; i < 4; i++)
        {
            await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId, password = "wrong-pass-00" });
        }

        await api.LoginAsync(loginId, Password);
        for (var i = 0; i < 4; i++)
        {
            await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId, password = "wrong-pass-00" });
        }

        await api.LoginAsync(loginId, Password);
    }

    [Fact] // CSRF トークンは送信したセッション（Cookie）とログイン状態に結び付く
    public async Task Csrf_token_must_belong_to_the_same_session_and_user()
    {
        var other = api.Anonymous();
        var otherToken = await other.GetCsrfTokenAsync();

        var session = api.Anonymous();
        var anonymousToken = await session.GetCsrfTokenAsync();

        // ログイン自体も CSRF トークンが必要
        await AssertProblemAsync(
            await session.SendAsync(HttpMethod.Post, "/api/v1/auth/login", new { loginId = "admin", password = ApiFixture.ManagerPassword }, withCsrf: false),
            HttpStatusCode.BadRequest, ErrorCodes.CsrfInvalid);
        await AssertProblemAsync(
            await session.SendWithTokenAsync(HttpMethod.Post, "/api/v1/auth/login", new { loginId = "admin", password = ApiFixture.ManagerPassword }, otherToken),
            HttpStatusCode.BadRequest, ErrorCodes.CsrfInvalid);

        var login = await session.SendWithTokenAsync(
            HttpMethod.Post, "/api/v1/auth/login", new { loginId = "admin", password = ApiFixture.ManagerPassword }, anonymousToken);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // ログイン前に取ったトークンは使えない（画面はログイン直後に取り直す）
        var site = new { code = TestScenario.Unique("C"), name = "CSRF確認" };
        await AssertProblemAsync(
            await session.SendWithTokenAsync(HttpMethod.Post, "/api/v1/factory-sites", site, anonymousToken),
            HttpStatusCode.BadRequest, ErrorCodes.CsrfInvalid);
        await AssertProblemAsync(
            await session.SendWithTokenAsync(HttpMethod.Post, "/api/v1/factory-sites", site, "not-a-token"),
            HttpStatusCode.BadRequest, ErrorCodes.CsrfInvalid);

        var fresh = await session.GetCsrfTokenAsync();
        Assert.Equal(HttpStatusCode.Created, (await session.SendWithTokenAsync(HttpMethod.Post, "/api/v1/factory-sites", site, fresh)).StatusCode);
    }

    [Fact] // ログアウト：CSRF 必須、以後は 401、記録が残る
    public async Task Logout_requires_csrf_and_ends_the_session()
    {
        var (op, loginId) = await CreateOperatorAsync("Inspector");
        var session = await api.LoginAsync(loginId, Password);

        await AssertProblemAsync(
            await session.SendAsync(HttpMethod.Post, "/api/v1/auth/logout", null, withCsrf: false),
            HttpStatusCode.BadRequest, ErrorCodes.CsrfInvalid);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/v1/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await session.PostAsync("/api/v1/auth/logout")).StatusCode);
        await AssertProblemAsync(await session.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        var admin = await api.LoginAsync("admin");
        var logs = await admin.GetJsonAsync<PagedResult<AuditLogDto>>($"/api/v1/audit-logs?entityId={op.Id}&pageSize=50&sort=occurredAsc");
        var sessionEvents = logs.Items
            .Where(x => x.ActionType is AuditActionType.Login or AuditActionType.Logout)
            .Select(x => x.ActionType)
            .ToArray();
        Assert.Equal(new[] { AuditActionType.Login, AuditActionType.Logout }, sessionEvents);
    }

    [Fact] // API-05：パスワード再設定・ロール変更で、ほかの端末のログイン中のセッションも無効になる
    public async Task Password_reset_and_role_change_end_existing_sessions()
    {
        // SecurityStamp の確認間隔（本番 1分）を 0 にしたホストで、次のリクエストから反映されることを確かめる
        await using var factory = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        var (op, loginId) = await CreateOperatorAsync("Inspector");
        var admin = await api.LoginAsync("admin");

        var device = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(device, loginId, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await device.GetAsync("/api/v1/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsync($"/api/v1/operators/{op.Id}/password", new { newPassword = "changed-pass-02" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.GetAsync("/api/v1/auth/me")).StatusCode);

        var again = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(again, loginId, "changed-pass-02")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await again.GetAsync("/api/v1/dashboard")).StatusCode);

        await ReadAsync<OperatorDto>(
            await admin.PutAsync($"/api/v1/operators/{op.Id}", new { displayName = op.DisplayName, role = "MaintenanceManager" }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Unauthorized, (await again.GetAsync("/api/v1/auth/me")).StatusCode);

        // 新しいロールで入り直すと管理者の画面が使える
        var promoted = TestScenario.Session(factory);
        Assert.Equal(HttpStatusCode.OK, (await TestScenario.LoginAsync(promoted, loginId, "changed-pass-02")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await promoted.GetAsync("/api/v1/dashboard")).StatusCode);

        // 後始末：管理者を増やしたままにしない（保全管理者0名チェックの前提を崩さない）
        await ReadAsync<OperatorDto>(
            await admin.PutAsync($"/api/v1/operators/{op.Id}", new { displayName = op.DisplayName, role = "Inspector" }), HttpStatusCode.OK);
        await ReadAsync<OperatorDto>(await admin.PatchAsync($"/api/v1/operators/{op.Id}/active", new { isActive = false }), HttpStatusCode.OK);
    }

    [Fact] // 詳細設計書 10 章：ログインは1分あたりの回数を制限し、超えたら 429
    public async Task Login_is_rate_limited()
    {
        await using var factory = api.Factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:LoginPermitPerMinute", "3"));
        var session = TestScenario.Session(factory);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await TestScenario.LoginAsync(session, "no-such-user", "x")).StatusCode);
        }

        await AssertProblemAsync(await TestScenario.LoginAsync(session, "admin", ApiFixture.ManagerPassword), (HttpStatusCode)429, ErrorCodes.RateLimited);

        // 制限はログインだけ（ほかの API は対象外）
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/health/live")).StatusCode);
    }

    [Fact] // 認証 Cookie は JavaScript から読めず、CSRF Cookie は同一サイトのみ
    public async Task Cookies_are_http_only_with_same_site()
    {
        using var client = api.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var csrf = await client.GetAsync("/api/v1/auth/csrf");
        var csrfCookie = Assert.Single(csrf.Headers.GetValues("Set-Cookie"), c => c.StartsWith("fi.csrf=", StringComparison.Ordinal));
        Assert.Contains("httponly", csrfCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", csrfCookie, StringComparison.OrdinalIgnoreCase);

        using var doc = JsonDocument.Parse(await csrf.Content.ReadAsStringAsync());
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { loginId = "inspector3", password = ApiFixture.InspectorPassword }),
        };
        login.Headers.Add("X-CSRF-TOKEN", doc.RootElement.GetProperty("token").GetString());
        login.Headers.Add("Cookie", csrfCookie.Split(';')[0]);
        var response = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var authCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("fi.auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires=", authCookie, StringComparison.OrdinalIgnoreCase); // ブラウザを閉じると消える（isPersistent=false）
    }

    [Fact] // AC-01：未ログインはすべて 401、点検担当は管理者専用 API が 403
    public async Task Anonymous_gets_401_and_inspector_gets_403_on_manager_apis()
    {
        var anonymous = api.Anonymous();
        foreach (var url in new[]
        {
            "/api/v1/auth/me", "/api/v1/schedules/calendar?from=2026-11-01&to=2026-11-30", "/api/v1/inspections",
            "/api/v1/dashboard", "/api/v1/audit-logs", "/api/v1/operations/backups", "/api/v1/equipments",
        })
        {
            await AssertProblemAsync(await anonymous.GetAsync(url), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        }

        var inspector = await api.LoginAsync("inspector1");
        foreach (var url in new[]
        {
            "/api/v1/dashboard", "/api/v1/audit-logs", "/api/v1/operations/backups",
            "/api/v1/inspections/approval-pending", "/api/v1/inspections/abnormal", "/api/v1/inspections/not-started",
        })
        {
            await AssertProblemAsync(await inspector.GetAsync(url), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        }

        // 予定の作成・取消は管理者だけ
        await AssertProblemAsync(
            await inspector.PostAsync("/api/v1/schedules", new { scheduledDate = "2099-01-01", equipmentId = Guid.NewGuid(), inspectionTemplateId = Guid.NewGuid(), assignedOperatorId = Guid.NewGuid() }),
            HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact] // 入力の形式エラー：必須の欠落、長すぎる値、列挙型の数値指定
    public async Task Malformed_requests_are_rejected()
    {
        var anonymous = api.Anonymous();
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsync("/api/v1/auth/login", new { loginId = "admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await anonymous.PostAsync("/api/v1/auth/login", new { loginId = new string('a', 257), password = "x" })).StatusCode);

        var admin = await api.LoginAsync("admin");
        var location = await CreateLocationAsync(admin);
        var numericEnum = await admin.PostAsync("/api/v1/equipments", new { locationId = location, equipmentCode = TestScenario.Unique("E"), name = "x", equipmentType = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, numericEnum.StatusCode);
    }

    private async Task<(OperatorDto Operator, string LoginId)> CreateOperatorAsync(string role)
    {
        var admin = await api.LoginAsync("admin");
        var loginId = "auth-" + Guid.NewGuid().ToString("N")[..10];
        var op = await ReadAsync<OperatorDto>(
            await admin.PostAsync("/api/v1/operators", new { loginId, displayName = "認証テスト", role, password = Password }),
            HttpStatusCode.Created);
        return (op, loginId);
    }

    private static async Task<Guid> CreateLocationAsync(ApiSession admin)
    {
        var site = await ReadAsync<FactorySiteDto>(
            await admin.PostAsync("/api/v1/factory-sites", new { code = TestScenario.Unique("A"), name = "入力確認" }), HttpStatusCode.Created);
        var location = await ReadAsync<LocationDto>(
            await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "L1", name = "場所" }), HttpStatusCode.Created);
        return location.Id;
    }
}
