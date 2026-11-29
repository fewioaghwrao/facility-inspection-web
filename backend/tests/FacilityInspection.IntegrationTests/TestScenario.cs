using System.Net;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using FacilityInspection.Application.Schedules;
using Microsoft.AspNetCore.Mvc.Testing;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// テスト用の設備・予定を作り、点検を進める共通手順（デモの AIR-COMPRESSOR-DAILY を使う）。
/// 他のテストのデータと混ざらないよう、設備は毎回新しく作る。
/// </summary>
internal static class TestScenario
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9));

    public static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant();

    /// <summary>新しい設備を作り、指定日にその設備の予定を作る。</summary>
    public static async Task<ScheduleDto> CreateScheduleAsync(ApiSession admin, DateOnly date, string inspectorLoginId = "inspector2")
    {
        var suffix = Unique("T");
        var site = await ReadAsync<FactorySiteDto>(
            await admin.PostAsync("/api/v1/factory-sites", new { code = suffix, name = "テスト工場" }), HttpStatusCode.Created);
        var location = await ReadAsync<LocationDto>(
            await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "L1", name = "機械室" }), HttpStatusCode.Created);
        var equipment = await ReadAsync<EquipmentDto>(
            await admin.PostAsync("/api/v1/equipments", new { locationId = location.Id, equipmentCode = "E" + suffix, name = "テスト設備", equipmentType = "AirCompressor" }),
            HttpStatusCode.Created);
        var template = Assert.Single((await admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>(
            "/api/v1/templates?templateCode=AIR-COMPRESSOR-DAILY&activeOnly=true")).Items);
        var inspector = Assert.Single((await admin.GetJsonAsync<PagedResult<OperatorDto>>(
            $"/api/v1/operators?q={inspectorLoginId}&role=Inspector")).Items, o => o.LoginId == inspectorLoginId);
        return await ReadAsync<ScheduleDto>(
            await admin.PostAsync("/api/v1/schedules", new
            {
                scheduledDate = date.ToString("yyyy-MM-dd"),
                equipmentId = equipment.Id,
                inspectionTemplateId = template.Id,
                assignedOperatorId = inspector.Id,
            }),
            HttpStatusCode.Created);
    }

    public static async Task<InspectionDetailDto> StartAsync(ApiSession inspector, ScheduleDto schedule)
        => await ReadAsync<InspectionDetailDto>(
            await inspector.PostAsync($"/api/v1/schedules/{schedule.Id}/start", new { expectedRevision = schedule.InspectionRevision }),
            HttpStatusCode.OK);

    /// <summary>全項目を入力して下書き保存し、完了する。<paramref name="pressure"/> が 0.60～0.80 の外なら異常。</summary>
    public static async Task<InspectionStateResponse> FillAndCompleteAsync(ApiSession inspector, InspectionDetailDto started, decimal pressure = 0.70m)
    {
        var saved = await FillAsync(inspector, started, pressure);
        return await ReadAsync<InspectionStateResponse>(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = saved.Revision }), HttpStatusCode.OK);
    }

    /// <summary>全項目を入力して下書き保存する（完了はしない）。</summary>
    public static async Task<InspectionStateResponse> FillAsync(ApiSession inspector, InspectionDetailDto started, decimal pressure = 0.70m)
    {
        Guid Id(string name) => started.Results.Single(r => r.ItemName == name).TemplateItemId;
        var draft = new
        {
            expectedRevision = started.Revision,
            items = new object[]
            {
                new { templateItemId = Id("外観・異音"), checkValue = (bool?)true, numericValue = (decimal?)null, textValue = (string?)null, comment = (string?)null },
                new { templateItemId = Id("吐出圧力"), checkValue = (bool?)null, numericValue = (decimal?)pressure, textValue = (string?)null, comment = (string?)null },
                new { templateItemId = Id("ドレン排出"), checkValue = (bool?)true, numericValue = (decimal?)null, textValue = (string?)null, comment = (string?)null },
                new { templateItemId = Id("特記事項"), checkValue = (bool?)null, numericValue = (decimal?)null, textValue = (string?)null, comment = (string?)null },
            },
        };
        return await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", draft), HttpStatusCode.OK);
    }

    /// <summary>設定を一部変えた別の API ホスト（DB・Cookie 暗号化キーは共有）用のセッション。</summary>
    public static ApiSession Session(WebApplicationFactory<Program> factory)
        => new(factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false }));

    public static async Task<HttpResponseMessage> LoginAsync(ApiSession session, string loginId, string password)
        => await session.PostAsync("/api/v1/auth/login", new { loginId, password });
}
