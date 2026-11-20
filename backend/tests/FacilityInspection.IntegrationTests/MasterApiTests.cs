using System.Net;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Operators;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class MasterApiTests(ApiFixture api)
{
    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant();

    [Fact] // AC-01
    public async Task Masters_require_manager_role()
    {
        var anonymous = api.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/factory-sites")).StatusCode);

        var inspector = await api.LoginAsync("inspector1");
        foreach (var url in new[] { "/api/v1/factory-sites", "/api/v1/locations", "/api/v1/equipments", "/api/v1/templates", "/api/v1/operators" })
        {
            await AssertProblemAsync(await inspector.GetAsync(url), HttpStatusCode.Forbidden, "forbidden");
        }
    }

    [Fact]
    public async Task Write_without_csrf_token_is_rejected()
    {
        var admin = await api.LoginAsync("admin");
        var response = await admin.SendAsync(HttpMethod.Post, "/api/v1/factory-sites", new { code = Unique("F"), name = "x" }, withCsrf: false);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "csrf_invalid");
    }

    [Fact]
    public async Task Site_location_equipment_flow()
    {
        var admin = await api.LoginAsync("admin");

        var siteCode = Unique("f");
        var site = await ReadAsync<FactorySiteDto>(
            await admin.PostAsync("/api/v1/factory-sites", new { code = siteCode.ToLowerInvariant(), name = "テスト工場" }),
            HttpStatusCode.Created);
        Assert.Equal(siteCode, site.Code);
        await AssertProblemAsync(
            await admin.PostAsync("/api/v1/factory-sites", new { code = siteCode, name = "重複" }),
            HttpStatusCode.Conflict, "factory_site_code_exists");

        var location = await ReadAsync<LocationDto>(
            await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "room-a", name = "A室", floor = "2F" }),
            HttpStatusCode.Created);
        Assert.Equal(siteCode, location.FactorySiteCode);

        var equipmentCode = Unique("eq");
        var equipment = await ReadAsync<EquipmentDto>(
            await admin.PostAsync("/api/v1/equipments", new
            {
                locationId = location.Id,
                equipmentCode,
                name = "テスト設備",
                equipmentType = "AirCompressor",
                installedOn = "2024-04-01",
            }),
            HttpStatusCode.Created);
        Assert.Equal(EquipmentStatus.InService, equipment.Status);
        Assert.Equal(new DateOnly(2024, 4, 1), equipment.InstalledOn);
        Assert.Equal(site.Id, equipment.FactorySiteId);

        await AssertProblemAsync(
            await admin.PostAsync("/api/v1/equipments", new { locationId = location.Id, equipmentCode, name = "重複", equipmentType = "Other" }),
            HttpStatusCode.Conflict, "equipment_code_exists");

        // 未定義の列挙値・数値での列挙値は 400
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/equipments",
            new { locationId = location.Id, equipmentCode = Unique("eq"), name = "x", equipmentType = 1 })).StatusCode);

        var retired = await ReadAsync<EquipmentDto>(
            await admin.PutAsync($"/api/v1/equipments/{equipment.Id}", new { locationId = location.Id, name = "改名", status = "Retired" }),
            HttpStatusCode.OK);
        Assert.Equal(EquipmentStatus.Retired, retired.Status);
        await AssertProblemAsync(
            await admin.PutAsync($"/api/v1/equipments/{equipment.Id}", new { locationId = location.Id, name = "改名", status = "InService" }),
            HttpStatusCode.Conflict, "invalid_transition");

        var page = await admin.GetJsonAsync<PagedResult<EquipmentDto>>(
            $"/api/v1/equipments?factorySiteId={site.Id}&status=Retired&sort=name&page=1&pageSize=5");
        Assert.Equal(1, page.TotalCount);

        // 無効な工場配下には場所を作れない
        await ReadAsync<FactorySiteDto>(await admin.PatchAsync($"/api/v1/factory-sites/{site.Id}/active", new { isActive = false }), HttpStatusCode.OK);
        await AssertProblemAsync(
            await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "room-b", name = "B室" }),
            HttpStatusCode.Conflict, "inactive_reference");

        await AssertProblemAsync(await admin.GetAsync("/api/v1/equipments?sort=bogus"), HttpStatusCode.UnprocessableEntity, "validation_failed");
        await AssertProblemAsync(await admin.GetAsync($"/api/v1/equipments/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "not_found");
    }

    [Fact] // DB-09 の前提：版管理と有効版の切替
    public async Task Template_versioning_flow()
    {
        var admin = await api.LoginAsync("admin");
        var code = Unique("tpl");
        object[] items =
        [
            new { itemName = "外観", inputType = "NormalAbnormal", displayOrder = 0, isRequired = true },
            new { itemName = "圧力", inputType = "Numeric", unit = "MPa", minimumValue = 0.6m, maximumValue = 0.8m, displayOrder = 1, isRequired = true },
        ];

        var v1 = await ReadAsync<TemplateDetailDto>(
            await admin.PostAsync("/api/v1/templates", new { templateCode = code, name = "日常点検", equipmentType = "AirCompressor", items }),
            HttpStatusCode.Created);
        Assert.False(v1.IsPublished);
        Assert.Equal(2, v1.Items.Count);

        // 非数値に閾値 → 422
        await AssertProblemAsync(
            await admin.PutAsync($"/api/v1/templates/{v1.Id}", new
            {
                name = "日常点検",
                items = new[] { new { itemName = "外観", inputType = "NormalAbnormal", minimumValue = 1m, displayOrder = 0, isRequired = true } },
            }),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        // ドラフトの項目置き換え（表示順の入れ替えを含む）
        var edited = await ReadAsync<TemplateDetailDto>(
            await admin.PutAsync($"/api/v1/templates/{v1.Id}", new
            {
                name = "日常点検（改）",
                items = new object[]
                {
                    new { itemName = "圧力", inputType = "Numeric", unit = "MPa", minimumValue = 0.6m, maximumValue = 0.8m, displayOrder = 0, isRequired = true },
                    new { itemName = "外観", inputType = "NormalAbnormal", displayOrder = 1, isRequired = true },
                    new { itemName = "特記事項", inputType = "Text", displayOrder = 2, isRequired = false },
                },
            }),
            HttpStatusCode.OK);
        Assert.Equal(new[] { "圧力", "外観", "特記事項" }, edited.Items.Select(i => i.ItemName));

        var published = await ReadAsync<TemplateDetailDto>(await admin.PostAsync($"/api/v1/templates/{v1.Id}/publish", new { activate = true }), HttpStatusCode.OK);
        Assert.True(published.IsPublished);
        Assert.True(published.IsActive);

        await AssertProblemAsync(
            await admin.PutAsync($"/api/v1/templates/{v1.Id}", new { name = "x", items }),
            HttpStatusCode.Conflict, "template_locked");
        await AssertProblemAsync(await admin.DeleteAsync($"/api/v1/templates/{v1.Id}"), HttpStatusCode.Conflict, "template_locked");

        var v2 = await ReadAsync<TemplateDetailDto>(await admin.PostAsync($"/api/v1/templates/{v1.Id}/versions"), HttpStatusCode.Created);
        Assert.Equal(2, v2.Version);
        Assert.Equal(3, v2.Items.Count);
        Assert.Empty(v2.Items.Select(i => i.Id).Intersect(published.Items.Select(i => i.Id)));
        await AssertProblemAsync(await admin.PostAsync($"/api/v1/templates/{v1.Id}/versions"), HttpStatusCode.Conflict, "template_draft_exists");

        // v2 公開 → v1 は自動で無効化（部分UNIQUE に違反しない）
        await ReadAsync<TemplateDetailDto>(await admin.PostAsync($"/api/v1/templates/{v2.Id}/publish", new { activate = true }), HttpStatusCode.OK);
        var versions = await admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>($"/api/v1/templates?templateCode={code}");
        Assert.Equal(2, versions.TotalCount);
        Assert.True(versions.Items.Single(t => t.Version == 2).IsActive);
        Assert.False(versions.Items.Single(t => t.Version == 1).IsActive);

        // 旧版へ戻す
        await ReadAsync<TemplateDetailDto>(await admin.PatchAsync($"/api/v1/templates/{v1.Id}/active", new { isActive = true }), HttpStatusCode.OK);
        var latest = await admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>($"/api/v1/templates?templateCode={code}&activeOnly=true");
        Assert.Equal(1, Assert.Single(latest.Items).Version);

        // ドラフト削除
        var v3 = await ReadAsync<TemplateDetailDto>(await admin.PostAsync($"/api/v1/templates/{v2.Id}/versions"), HttpStatusCode.Created);
        Assert.Equal(3, v3.Version);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/templates/{v3.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/templates/{v3.Id}")).StatusCode);
    }

    [Fact] // WEB-ADM-012
    public async Task Operator_management_flow()
    {
        var admin = await api.LoginAsync("admin");
        var loginId = "user-" + Guid.NewGuid().ToString("N")[..8];

        await AssertProblemAsync(
            await admin.PostAsync("/api/v1/operators", new { loginId, displayName = "新人", role = "Inspector", password = "short" }),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        var created = await ReadAsync<OperatorDto>(
            await admin.PostAsync("/api/v1/operators", new { loginId, displayName = "新人", role = "Inspector", password = "initial-pass-01" }),
            HttpStatusCode.Created);
        Assert.Equal(OperatorRole.Inspector, created.Role);
        await AssertProblemAsync(
            await admin.PostAsync("/api/v1/operators", new { loginId = loginId.ToUpperInvariant(), displayName = "重複", role = "Inspector", password = "initial-pass-01" }),
            HttpStatusCode.Conflict, "login_id_exists");

        // 新しい担当者でログインでき、Inspector なので管理APIは 403
        var newcomer = await api.LoginAsync(loginId, "initial-pass-01");
        Assert.Equal(HttpStatusCode.Forbidden, (await newcomer.GetAsync("/api/v1/operators")).StatusCode);

        // パスワード再設定 → 新パスワードでログイン
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsync($"/api/v1/operators/{created.Id}/password", new { newPassword = "changed-pass-02" })).StatusCode);
        await api.LoginAsync(loginId, "changed-pass-02");

        // 無効化 → 既存セッションも新規ログインも不可
        var disabled = await ReadAsync<OperatorDto>(await admin.PatchAsync($"/api/v1/operators/{created.Id}/active", new { isActive = false }), HttpStatusCode.OK);
        Assert.False(disabled.IsActive);
        Assert.Equal(HttpStatusCode.Unauthorized, (await newcomer.GetAsync("/api/v1/auth/me")).StatusCode);
        var failed = await api.Anonymous().PostAsync("/api/v1/auth/login", new { loginId, password = "changed-pass-02" });
        Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);

        var list = await admin.GetJsonAsync<PagedResult<OperatorDto>>($"/api/v1/operators?includeInactive=true&q={loginId}");
        Assert.False(Assert.Single(list.Items).IsActive);
    }

    [Fact] // 要件定義書 5.5：有効な MaintenanceManager を0名にしない
    public async Task Last_manager_cannot_be_removed()
    {
        var admin = await api.LoginAsync("admin");
        var me = await admin.GetJsonAsync<MeResponse>("/api/v1/auth/me");

        await AssertProblemAsync(
            await admin.PatchAsync($"/api/v1/operators/{me.OperatorId}/active", new { isActive = false }),
            HttpStatusCode.Conflict, "cannot_deactivate_self");

        var managers = await admin.GetJsonAsync<PagedResult<OperatorDto>>("/api/v1/operators?role=MaintenanceManager&pageSize=100");
        if (managers.TotalCount == 1)
        {
            await AssertProblemAsync(
                await admin.PutAsync($"/api/v1/operators/{me.OperatorId}", new { displayName = "管理者", role = "Inspector" }),
                HttpStatusCode.Conflict, "last_manager");
        }

        // 2人目の管理者を作れば、その人は降格できる
        var second = await ReadAsync<OperatorDto>(
            await admin.PostAsync("/api/v1/operators", new
            {
                loginId = "mgr-" + Guid.NewGuid().ToString("N")[..8],
                displayName = "副管理者",
                role = "MaintenanceManager",
                password = "manager-pass-01",
            }),
            HttpStatusCode.Created);
        var demoted = await ReadAsync<OperatorDto>(
            await admin.PutAsync($"/api/v1/operators/{second.Id}", new { displayName = "副管理者", role = "Inspector" }),
            HttpStatusCode.OK);
        Assert.Equal(OperatorRole.Inspector, demoted.Role);
    }

    [Fact] // 未完了の点検がある Inspector はロール変更不可
    public async Task Inspector_with_open_inspections_cannot_change_role()
    {
        var admin = await api.LoginAsync("admin");
        var inspectors = await admin.GetJsonAsync<PagedResult<OperatorDto>>("/api/v1/operators?q=inspector1");
        var inspector1 = Assert.Single(inspectors.Items);

        await AssertProblemAsync(
            await admin.PutAsync($"/api/v1/operators/{inspector1.Id}", new { displayName = inspector1.DisplayName, role = "MaintenanceManager" }),
            HttpStatusCode.Conflict, "operator_has_open_inspections");
    }

    private sealed record MeResponse(Guid OperatorId, string LoginId, string DisplayName, string? Role);
}
