using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FacilityInspection.Client.Api;

namespace FacilityInspection.Client.Tests;

/// <summary>
/// エンドポイントの契約：バックエンドの Controller と同じパス・HTTP メソッド・本文・クエリで呼んでいるか。
/// （frontend/lib/api/endpoints.ts と同じ呼び方になっていることも確かめる）
/// </summary>
public class EndpointContractTests
{
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Id2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateOnly D1 = new(2026, 12, 1);
    private static readonly DateOnly D2 = new(2026, 12, 31);

    public sealed record Case(string Name, Func<ApiClient, Task> Call, string Method, string PathAndQuery, string? Body)
    {
        public override string ToString() => Name;
    }

    public static IEnumerable<object[]> Cases()
    {
        static object[] C(string name, Func<ApiClient, Task> call, string method, string path, string? body = null)
            => [new Case(name, call, method, path, body)];

        // ---- 認証 ----
        yield return C("auth.me", a => a.Auth.MeAsync(), "GET", "/api/v1/auth/me");
        yield return C("auth.login", a => a.Auth.LoginAsync("admin", "pw"), "POST", "/api/v1/auth/login", """{"loginId":"admin","password":"pw"}""");
        yield return C("auth.logout", a => a.Auth.LogoutAsync(), "POST", "/api/v1/auth/logout");

        // ---- 予定 ----
        yield return C("schedules.calendar", a => a.Schedules.CalendarAsync(D1, D2), "GET", "/api/v1/schedules/calendar?from=2026-12-01&to=2026-12-31");
        yield return C("schedules.calendar(担当)", a => a.Schedules.CalendarAsync(D1, D2, Id), "GET", $"/api/v1/schedules/calendar?from=2026-12-01&to=2026-12-31&assignedOperatorId={Id}");
        yield return C("schedules.search", a => a.Schedules.SearchAsync(new ScheduleSearch(From: D1, To: D1, PageSize: 100, Sort: "equipment", IncludeCancelled: true)),
            "GET", "/api/v1/schedules?includeCancelled=true&from=2026-12-01&to=2026-12-01&pageSize=100&sort=equipment");
        yield return C("schedules.search(状態)", a => a.Schedules.SearchAsync(new ScheduleSearch(Status: InspectionStatus.Returned, EquipmentId: Id, AssignedOperatorId: Id2)),
            "GET", $"/api/v1/schedules?assignedOperatorId={Id2}&equipmentId={Id}&status=Returned");
        yield return C("schedules.create", a => a.Schedules.CreateAsync(new ScheduleInput(D1, Id, Id2, Id, null)), "POST", "/api/v1/schedules",
            $$"""{"scheduledDate":"2026-12-01","equipmentId":"{{Id}}","inspectionTemplateId":"{{Id2}}","assignedOperatorId":"{{Id}}","notes":null}""");
        yield return C("schedules.update", a => a.Schedules.UpdateAsync(Id, new ScheduleInput(D2, Id, Id2, Id2, "備考")), "PUT", $"/api/v1/schedules/{Id}",
            $$"""{"scheduledDate":"2026-12-31","equipmentId":"{{Id}}","inspectionTemplateId":"{{Id2}}","assignedOperatorId":"{{Id2}}","notes":"備考"}""");
        yield return C("schedules.cancel", a => a.Schedules.CancelAsync(Id, "雨天"), "POST", $"/api/v1/schedules/{Id}/cancel", """{"reason":"雨天"}""");
        yield return C("schedules.cancel(理由なし)", a => a.Schedules.CancelAsync(Id, null), "POST", $"/api/v1/schedules/{Id}/cancel", """{"reason":null}""");
        yield return C("schedules.start", a => a.Schedules.StartAsync(Id, 3), "POST", $"/api/v1/schedules/{Id}/start", """{"expectedRevision":3}""");
        yield return C("schedules.start(実績なし)", a => a.Schedules.StartAsync(Id, null), "POST", $"/api/v1/schedules/{Id}/start", """{"expectedRevision":null}""");

        // ---- 点検 ----
        yield return C("inspections.search", a => a.Inspections.SearchAsync(new InspectionSearch(FactorySiteId: Id, IncludeCancelled: false, Page: 2, PageSize: 5, Sort: "dateDesc")),
            "GET", $"/api/v1/inspections?factorySiteId={Id}&includeCancelled=false&page=2&pageSize=5&sort=dateDesc");
        yield return C("inspections.get", a => a.Inspections.GetAsync(Id), "GET", $"/api/v1/inspections/{Id}");
        yield return C("inspections.draft", a => a.Inspections.SaveDraftAsync(Id, 7, [new DraftItem(Id2, true, null, null, "ok")]), "PUT", $"/api/v1/inspections/{Id}/draft",
            $$"""{"expectedRevision":7,"items":[{"templateItemId":"{{Id2}}","checkValue":true,"numericValue":null,"textValue":null,"comment":"ok"}]}""");
        yield return C("inspections.draft(数値)", a => a.Inspections.SaveDraftAsync(Id, 1, [new DraftItem(Id2, null, 0.72m, null, null)]), "PUT", $"/api/v1/inspections/{Id}/draft",
            $$"""{"expectedRevision":1,"items":[{"templateItemId":"{{Id2}}","checkValue":null,"numericValue":0.72,"textValue":null,"comment":null}]}""");
        yield return C("inspections.complete", a => a.Inspections.CompleteAsync(Id, 8), "POST", $"/api/v1/inspections/{Id}/complete", """{"expectedRevision":8}""");
        yield return C("inspections.cancelStart", a => a.Inspections.CancelStartAsync(Id, 2), "POST", $"/api/v1/inspections/{Id}/cancel-start", """{"expectedRevision":2}""");
        yield return C("inspections.approve", a => a.Inspections.ApproveAsync(Id, 9), "POST", $"/api/v1/inspections/{Id}/approve", """{"expectedRevision":9}""");
        yield return C("inspections.return", a => a.Inspections.ReturnForCorrectionAsync(Id, 9, "再測定"), "POST", $"/api/v1/inspections/{Id}/return", """{"expectedRevision":9,"reason":"再測定"}""");
        yield return C("inspections.notStarted", a => a.Inspections.NotStartedAsync(new WorklistSearch(To: D2, Page: 1, PageSize: 5)), "GET", "/api/v1/inspections/not-started?to=2026-12-31&page=1&pageSize=5");
        yield return C("inspections.approvalPending", a => a.Inspections.ApprovalPendingAsync(new WorklistSearch(D1, D2, Id)), "GET", $"/api/v1/inspections/approval-pending?from=2026-12-01&to=2026-12-31&factorySiteId={Id}");
        yield return C("inspections.abnormal", a => a.Inspections.AbnormalAsync(new WorklistSearch(EquipmentId: Id, Sort: "equipment")), "GET", $"/api/v1/inspections/abnormal?equipmentId={Id}&sort=equipment");

        // ---- 写真（削除・取得。登録は multipart なので別のテスト） ----
        yield return C("photos.remove", a => a.Photos.RemoveAsync(Id, 5), "DELETE", $"/api/v1/photos/{Id}?expectedRevision=5");
        yield return C("photos.content", a => a.Photos.GetContentAsync($"/api/v1/photos/{Id}/content"), "GET", $"/api/v1/photos/{Id}/content");

        // ---- ダッシュボード ----
        yield return C("dashboard", a => a.Dashboard.GetAsync(), "GET", "/api/v1/dashboard");
        yield return C("dashboard(日付)", a => a.Dashboard.GetAsync(D1), "GET", "/api/v1/dashboard?date=2026-12-01");

        // ---- 工場 ----
        yield return C("sites.search", a => a.Sites.SearchAsync(new ListQuery(1, 20, Q: "第1"), true), "GET", "/api/v1/factory-sites?page=1&pageSize=20&q=%E7%AC%AC1&includeInactive=true");
        yield return C("sites.create", a => a.Sites.CreateAsync("F1", "第1工場", null), "POST", "/api/v1/factory-sites", """{"code":"F1","name":"第1工場","description":null}""");
        yield return C("sites.update", a => a.Sites.UpdateAsync(Id, "第1工場", "説明"), "PUT", $"/api/v1/factory-sites/{Id}", """{"name":"第1工場","description":"説明"}""");
        yield return C("sites.active", a => a.Sites.SetActiveAsync(Id, false), "PATCH", $"/api/v1/factory-sites/{Id}/active", """{"isActive":false}""");

        // ---- 設置場所 ----
        yield return C("locations.search", a => a.Locations.SearchAsync(new ListQuery(PageSize: 100, Sort: "code"), Id, false), "GET", $"/api/v1/locations?pageSize=100&sort=code&factorySiteId={Id}&includeInactive=false");
        yield return C("locations.create", a => a.Locations.CreateAsync(Id, "L1", "機械室", "1F", null), "POST", "/api/v1/locations",
            $$"""{"factorySiteId":"{{Id}}","code":"L1","name":"機械室","floor":"1F","description":null}""");
        yield return C("locations.update", a => a.Locations.UpdateAsync(Id, "機械室", null, null), "PUT", $"/api/v1/locations/{Id}", """{"name":"機械室","floor":null,"description":null}""");
        yield return C("locations.active", a => a.Locations.SetActiveAsync(Id, true), "PATCH", $"/api/v1/locations/{Id}/active", """{"isActive":true}""");

        // ---- 設備 ----
        yield return C("equipments.search", a => a.Equipments.SearchAsync(new ListQuery(PageSize: 100, Sort: "location"), status: EquipmentStatus.InService),
            "GET", "/api/v1/equipments?pageSize=100&sort=location&status=InService");
        yield return C("equipments.search(全条件)", a => a.Equipments.SearchAsync(new ListQuery(1, 20, "location", "AC"), Id, Id2, EquipmentType.AirCompressor, EquipmentStatus.Suspended),
            "GET", $"/api/v1/equipments?page=1&pageSize=20&sort=location&q=AC&factorySiteId={Id}&locationId={Id2}&equipmentType=AirCompressor&status=Suspended");
        yield return C("equipments.create", a => a.Equipments.CreateAsync(new EquipmentCreate(Id, "AC-01", "コンプレッサー", EquipmentType.AirCompressor, null, null, null, D1, null)),
            "POST", "/api/v1/equipments",
            $$"""{"locationId":"{{Id}}","equipmentCode":"AC-01","name":"コンプレッサー","equipmentType":"AirCompressor","manufacturer":null,"modelNumber":null,"serialNumber":null,"installedOn":"2026-12-01","notes":null}""");
        yield return C("equipments.update", a => a.Equipments.UpdateAsync(Id, new EquipmentUpdate(Id2, "ポンプ", "M", "X", "S", null, "n", EquipmentStatus.Retired)),
            "PUT", $"/api/v1/equipments/{Id}",
            $$"""{"locationId":"{{Id2}}","name":"ポンプ","manufacturer":"M","modelNumber":"X","serialNumber":"S","installedOn":null,"notes":"n","status":"Retired"}""");

        // ---- 点検票 ----
        yield return C("templates.search", a => a.Templates.SearchAsync(new ListQuery(PageSize: 100, Sort: "code"), activeOnly: true), "GET", "/api/v1/templates?pageSize=100&sort=code&activeOnly=true");
        yield return C("templates.search(版)", a => a.Templates.SearchAsync(new ListQuery(PageSize: 50, Sort: "code"), templateCode: "AIR-W", equipmentType: EquipmentType.Ventilation, latestOnly: false),
            "GET", "/api/v1/templates?pageSize=50&sort=code&templateCode=AIR-W&equipmentType=Ventilation&latestOnly=false");
        yield return C("templates.get", a => a.Templates.GetAsync(Id), "GET", $"/api/v1/templates/{Id}");
        yield return C("templates.create", a => a.Templates.CreateAsync("AIR-W", "週次", EquipmentType.AirCompressor, []), "POST", "/api/v1/templates",
            """{"templateCode":"AIR-W","name":"週次","equipmentType":"AirCompressor","items":[]}""");
        yield return C("templates.updateDraft", a => a.Templates.UpdateDraftAsync(Id, "週次", [new TemplateItemInput("圧力", InputType.Numeric, "MPa", 0.6m, 0.8m, 0, true, true, null)]),
            "PUT", $"/api/v1/templates/{Id}",
            """{"name":"週次","items":[{"itemName":"圧力","inputType":"Numeric","unit":"MPa","minimumValue":0.6,"maximumValue":0.8,"displayOrder":0,"isRequired":true,"isActive":true,"description":null}]}""");
        yield return C("templates.deleteDraft", a => a.Templates.DeleteDraftAsync(Id), "DELETE", $"/api/v1/templates/{Id}");
        yield return C("templates.nextVersion", a => a.Templates.CreateNextVersionAsync(Id), "POST", $"/api/v1/templates/{Id}/versions");
        yield return C("templates.publish", a => a.Templates.PublishAsync(Id, false), "POST", $"/api/v1/templates/{Id}/publish", """{"activate":false}""");
        yield return C("templates.active", a => a.Templates.SetActiveAsync(Id, true), "PATCH", $"/api/v1/templates/{Id}/active", """{"isActive":true}""");

        // ---- 担当者 ----
        yield return C("operators.search", a => a.Operators.SearchAsync(new ListQuery(PageSize: 100, Sort: "displayName"), Role.Inspector, false),
            "GET", "/api/v1/operators?pageSize=100&sort=displayName&role=Inspector&includeInactive=false");
        yield return C("operators.create", a => a.Operators.CreateAsync("insp9", "点検 九郎", Role.Inspector, "pass1234word"), "POST", "/api/v1/operators",
            """{"loginId":"insp9","displayName":"点検 九郎","role":"Inspector","password":"pass1234word"}""");
        yield return C("operators.update", a => a.Operators.UpdateAsync(Id, "保全 花子", Role.MaintenanceManager), "PUT", $"/api/v1/operators/{Id}",
            """{"displayName":"保全 花子","role":"MaintenanceManager"}""");
        yield return C("operators.active", a => a.Operators.SetActiveAsync(Id, false), "PATCH", $"/api/v1/operators/{Id}/active", """{"isActive":false}""");
        yield return C("operators.password", a => a.Operators.ResetPasswordAsync(Id, "newpass1234"), "POST", $"/api/v1/operators/{Id}/password", """{"newPassword":"newpass1234"}""");

        // ---- 監査 ----
        yield return C("audit.search", a => a.Audit.SearchAsync(new AuditSearch(D1, D2, Id, AuditActionType.Approve, AuditEntityType.Inspection, Id2, false, 1, 10)),
            "GET", $"/api/v1/audit-logs?from=2026-12-01&to=2026-12-31&operatorId={Id}&actionType=Approve&entityType=Inspection&entityId={Id2}&succeeded=false&page=1&pageSize=10");
        yield return C("audit.trail", a => a.Audit.SearchAsync(new AuditSearch(EntityId: Id, Sort: "occurredAsc", PageSize: 100)),
            "GET", $"/api/v1/audit-logs?entityId={Id}&pageSize=100&sort=occurredAsc");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Calls(Case c)
    {
        var handler = Handler();
        using var api = new ApiClient(new Uri("https://facility-api.example.com/"), handler);

        await c.Call(api);

        var request = handler.Requests.Last(r => !r.Url.EndsWith("/auth/csrf", StringComparison.Ordinal));
        Assert.Equal(c.Method, request.Method.Method);
        Assert.Equal("https://facility-api.example.com" + c.PathAndQuery, request.Url);
        if (c.Method == "GET")
        {
            Assert.Null(request.Csrf); // 参照系には CSRF トークンを付けない
        }
        else
        {
            Assert.Equal("token", request.Csrf); // 状態変更には必ず付ける
        }

        if (c.Body is null)
        {
            Assert.True(string.IsNullOrEmpty(request.Body), $"本文なしのはず：{request.Body}");
        }
        else
        {
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(c.Body), JsonNode.Parse(request.Body!)), $"本文が違う：{request.Body}");
        }
    }

    [Fact]
    public void AllEndpointGroupsAreCovered()
    {
        // ApiClient の公開メソッドがすべて上の表に出てくること（追加し忘れの検出）
        var names = Cases().Select(c => ((Case)c[0]).Name.Split('(')[0]).ToHashSet();
        var groups = new Dictionary<Type, string>
        {
            [typeof(AuthApi)] = "auth", [typeof(ScheduleApi)] = "schedules", [typeof(InspectionApi)] = "inspections", [typeof(PhotoApi)] = "photos",
            [typeof(DashboardApi)] = "dashboard", [typeof(SiteApi)] = "sites", [typeof(LocationApi)] = "locations", [typeof(EquipmentApi)] = "equipments",
            [typeof(TemplateApi)] = "templates", [typeof(OperatorApi)] = "operators", [typeof(AuditApi)] = "audit",
        };
        var missing = new List<string>();
        foreach (var (type, prefix) in groups)
        {
            foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
            {
                var action = m.Name.Replace("Async", string.Empty);
                var hit = names.Any(n => n.StartsWith(prefix, StringComparison.Ordinal) && string.Equals(n.Split('.').ElementAtOrDefault(1) ?? n, Map(prefix, action), StringComparison.OrdinalIgnoreCase));
                if (!hit && !(prefix == "photos" && action == "Upload") && !(prefix == "dashboard" && action == "Get"))
                {
                    missing.Add($"{prefix}.{action}");
                }
            }
        }

        Assert.True(missing.Count == 0, "表にない API：" + string.Join(", ", missing));
    }

    private static string Map(string prefix, string action) => (prefix, action) switch
    {
        ("auth", "Me") => "me",
        ("schedules", "Search") => "search",
        ("inspections", "SaveDraft") => "draft",
        ("inspections", "ReturnForCorrection") => "return",
        ("inspections", "Get") => "get",
        ("photos", "Remove") => "remove",
        ("photos", "GetContent") => "content",
        ("sites" or "locations" or "templates" or "operators", "SetActive") => "active",
        ("templates", "CreateNextVersion") => "nextVersion",
        ("operators", "ResetPassword") => "password",
        ("audit", "Search") => "search",
        _ => action,
    };

    [Fact]
    public async Task PhotoUpload_IsMultipartWithRevisionAndContentType()
    {
        var handler = Handler();
        using var api = new ApiClient(new Uri("https://facility-api.example.com/"), handler);

        await api.Photos.UploadAsync(Id, Id2, [1, 2, 3], "現場.JPG", 6, caption: "異音箇所");

        var r = handler.Requests.Last();
        Assert.Equal("POST", r.Method.Method);
        Assert.Equal($"https://facility-api.example.com/api/v1/inspections/{Id}/results/{Id2}/photos", r.Url);
        Assert.Equal("token", r.Csrf);
        Assert.Contains("multipart/form-data", r.ContentType);
        Assert.Contains("name=file", r.Body);
        Assert.Contains("Content-Type: image/jpeg", r.Body);
        Assert.Contains("name=expectedRevision", r.Body);
        Assert.Contains("\r\n\r\n6\r\n", r.Body);
        Assert.Contains("異音箇所", r.Body);
    }

    [Fact]
    public async Task PhotoUpload_ResendsFreshBodyAfterCsrfRetry()
    {
        var uploads = 0;
        var handler = Handler(onPost: () => ++uploads == 1
            ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("""{"code":"csrf_invalid"}""") }
            : null);
        using var api = new ApiClient(new Uri("https://facility-api.example.com/"), handler);

        await api.Photos.UploadAsync(Id, Id2, [9, 9], "a.png", 1);

        var posts = handler.Requests.Where(r => r.Method == HttpMethod.Post).ToList();
        Assert.Equal(2, posts.Count);
        Assert.Contains("image/png", posts[1].Body); // 2回目も本文が空にならない
    }

    [Fact]
    public async Task Logout_DropsCsrfToken_SoNextLoginFetchesANewOne()
    {
        var handler = Handler();
        using var api = new ApiClient(new Uri("https://facility-api.example.com/"), handler);

        await api.Auth.LoginAsync("a", "b");
        await api.Sites.SetActiveAsync(Id, true);
        await api.Auth.LogoutAsync();
        await api.Sites.SetActiveAsync(Id, true);

        // ログイン前・ログイン後・ログアウト後で、それぞれ取り直す
        Assert.Equal(3, handler.Requests.Count(r => r.Url.EndsWith("/auth/csrf", StringComparison.Ordinal)));
    }

    internal static RecordingHandler Handler(Func<HttpResponseMessage?>? onPost = null) => new(onPost);

    internal sealed class RecordingHandler(Func<HttpResponseMessage?>? onPost) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Csrf, string? Body, string ContentType)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            request.Headers.TryGetValues("X-CSRF-TOKEN", out var csrf);
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add((request.Method, url, csrf?.FirstOrDefault(), body, request.Content?.Headers.ContentType?.ToString() ?? string.Empty));
            var path = request.RequestUri.AbsolutePath;
            if (path.EndsWith("/auth/csrf", StringComparison.Ordinal))
            {
                return Json("""{"token":"token","headerName":"X-CSRF-TOKEN"}""");
            }

            if (request.Method == HttpMethod.Post && onPost?.Invoke() is { } custom)
            {
                return custom;
            }

            if (request.Method == HttpMethod.Delete && path.Contains("/templates/", StringComparison.Ordinal)
                || path.EndsWith("/logout", StringComparison.Ordinal) || path.EndsWith("/password", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path.EndsWith("/content", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            }

            return Json(path.EndsWith("/calendar", StringComparison.Ordinal) ? "[]" : "{}");
        }

        private static HttpResponseMessage Json(string json)
            => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
