using System.Net;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using FacilityInspection.Application.Schedules;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ScheduleApiTests(ApiFixture api)
{
    // テストは日付に依存しないよう「明日以降」を使う（JST の日付境界を跨いでも過去日にならない）
    private static readonly DateOnly Tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9)).AddDays(1);

    [Fact] // WEB-ADM-011 / 要件定義書 5.1
    public async Task Create_makes_not_started_inspection_and_scopes_inspector_access()
    {
        var ctx = await Arrange.CreateAsync(api);
        var created = await ReadAsync<ScheduleDto>(
            await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow, notes: "朝一で実施")),
            HttpStatusCode.Created);

        Assert.NotNull(created.InspectionId);
        Assert.Equal(InspectionStatus.NotStarted, created.InspectionStatus);
        Assert.Equal(1, created.InspectionRevision);
        Assert.Equal(ctx.EquipmentCode, created.EquipmentCode);
        Assert.Equal("inspector2", (await ctx.Admin.GetJsonAsync<OperatorDto>($"/api/v1/operators/{created.AssignedOperatorId}")).LoginId);

        // 担当者本人は参照でき、他の Inspector には存在を秘匿（404）
        var inspector2 = await api.LoginAsync("inspector2");
        var mine = await inspector2.GetJsonAsync<ScheduleDto>($"/api/v1/schedules/{created.Id}");
        Assert.Equal(created.Id, mine.Id);
        var list = await inspector2.GetJsonAsync<PagedResult<ScheduleDto>>($"/api/v1/schedules?from={Tomorrow:yyyy-MM-dd}&pageSize=100&assignedOperatorId={Guid.NewGuid()}");
        Assert.All(list.Items, x => Assert.Equal(created.AssignedOperatorId, x.AssignedOperatorId));
        Assert.Contains(list.Items, x => x.Id == created.Id);

        var inspector1 = await api.LoginAsync("inspector1");
        await AssertProblemAsync(await inspector1.GetAsync($"/api/v1/schedules/{created.Id}"), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await inspector1.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow.AddDays(1))), HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact] // AC-02 / DB-02：同設備・同日の有効予定を同時作成しても1件だけ
    public async Task Concurrent_creates_for_same_equipment_and_date_yield_one_schedule()
    {
        var ctx = await Arrange.CreateAsync(api);
        var date = Tomorrow.AddDays(3);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(date))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var r in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(r, HttpStatusCode.Conflict, "schedule_duplicate");
        }

        var found = await ctx.Admin.GetJsonAsync<PagedResult<ScheduleDto>>($"/api/v1/schedules?equipmentId={ctx.EquipmentId}&from={date:yyyy-MM-dd}&to={date:yyyy-MM-dd}");
        Assert.Equal(1, found.TotalCount);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        var scheduleId = Assert.Single(found.Items).Id;
        Assert.Equal(1, await db.Inspections.CountAsync(i => i.InspectionScheduleId == scheduleId));
    }

    [Fact] // DB-03：取消後は同設備・同日で再作成できる
    public async Task Cancelled_schedule_frees_the_slot()
    {
        var ctx = await Arrange.CreateAsync(api);
        var first = await ReadAsync<ScheduleDto>(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow)), HttpStatusCode.Created);
        await AssertProblemAsync(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow)), HttpStatusCode.Conflict, "schedule_duplicate");

        var cancelled = await ReadAsync<ScheduleDto>(
            await ctx.Admin.PostAsync($"/api/v1/schedules/{first.Id}/cancel", new { reason = "設備停止のため" }),
            HttpStatusCode.OK);
        Assert.True(cancelled.IsCancelled);
        Assert.Equal(2, cancelled.InspectionRevision);
        await AssertProblemAsync(await ctx.Admin.PostAsync($"/api/v1/schedules/{first.Id}/cancel", new { }), HttpStatusCode.Conflict, "schedule_locked");

        var second = await ReadAsync<ScheduleDto>(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow)), HttpStatusCode.Created);
        Assert.NotEqual(first.Id, second.Id);

        // 取消済みは既定で一覧に出ない
        var active = await ctx.Admin.GetJsonAsync<PagedResult<ScheduleDto>>($"/api/v1/schedules?equipmentId={ctx.EquipmentId}");
        Assert.Equal(second.Id, Assert.Single(active.Items).Id);
        var all = await ctx.Admin.GetJsonAsync<PagedResult<ScheduleDto>>($"/api/v1/schedules?equipmentId={ctx.EquipmentId}&includeCancelled=true");
        Assert.Equal(2, all.TotalCount);
    }

    [Fact] // 詳細設計書 6.1 の検証
    public async Task Create_validates_date_equipment_template_and_assignee()
    {
        var ctx = await Arrange.CreateAsync(api);

        await AssertProblemAsync(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow.AddDays(-2))),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        var manager = await ctx.Admin.GetJsonAsync<MeResponse>("/api/v1/auth/me");
        await AssertProblemAsync(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow, operatorId: manager.OperatorId)),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        var pumpTemplate = await ctx.FindActiveTemplateAsync("COOLING-PUMP-DAILY");
        await AssertProblemAsync(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow, templateId: pumpTemplate)),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        await ReadAsync<EquipmentDto>(
            await ctx.Admin.PutAsync($"/api/v1/equipments/{ctx.EquipmentId}", new { locationId = ctx.LocationId, name = "整備中", status = "UnderMaintenance" }),
            HttpStatusCode.OK);
        await AssertProblemAsync(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow)),
            HttpStatusCode.Conflict, "equipment_not_in_service");
    }

    [Fact] // 開始前のみ変更可。変更は Revision を進める。開始後は 409 schedule_locked
    public async Task Update_is_allowed_only_before_start()
    {
        var ctx = await Arrange.CreateAsync(api);
        var a = await ReadAsync<ScheduleDto>(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow)), HttpStatusCode.Created);
        var b = await ReadAsync<ScheduleDto>(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow.AddDays(1))), HttpStatusCode.Created);

        await AssertProblemAsync(await ctx.Admin.PutAsync($"/api/v1/schedules/{b.Id}", ctx.Body(Tomorrow)),
            HttpStatusCode.Conflict, "schedule_duplicate");

        var moved = await ReadAsync<ScheduleDto>(
            await ctx.Admin.PutAsync($"/api/v1/schedules/{b.Id}", ctx.Body(Tomorrow.AddDays(5), notes: "延期")),
            HttpStatusCode.OK);
        Assert.Equal(Tomorrow.AddDays(5), moved.ScheduledDate);
        Assert.Equal("延期", moved.Notes);
        Assert.Equal(2, moved.InspectionRevision);

        // 点検APIは次の段階で実装するため、開始状態は DB を直接操作して作る
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
            var inspection = await db.Inspections.SingleAsync(i => i.InspectionScheduleId == a.Id);
            var template = await db.InspectionTemplates.Include(t => t.Items).SingleAsync(t => t.Id == a.InspectionTemplateId);
            inspection.StartOrResume(a.AssignedOperatorId, template.Items, Guid.CreateVersion7, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await AssertProblemAsync(await ctx.Admin.PutAsync($"/api/v1/schedules/{a.Id}", ctx.Body(Tomorrow, notes: "x")),
            HttpStatusCode.Conflict, "schedule_locked");
        await AssertProblemAsync(await ctx.Admin.PostAsync($"/api/v1/schedules/{a.Id}/cancel", new { }),
            HttpStatusCode.Conflict, "schedule_locked");

        var inProgress = await ctx.Admin.GetJsonAsync<PagedResult<ScheduleDto>>($"/api/v1/schedules?equipmentId={ctx.EquipmentId}&status=InProgress");
        Assert.Equal(a.Id, Assert.Single(inProgress.Items).Id);
    }

    [Fact] // DB-10 / AC-03：NotStarted 行と実績欠損（移行データ）の両方を未実施として取得
    public async Task Not_started_filter_includes_schedules_without_inspection()
    {
        var ctx = await Arrange.CreateAsync(api);
        var normal = await ReadAsync<ScheduleDto>(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow)), HttpStatusCode.Created);

        Guid legacyId;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
            var legacy = new InspectionSchedule(
                Guid.CreateVersion7(), Tomorrow.AddDays(1), ctx.EquipmentId, normal.InspectionTemplateId, normal.AssignedOperatorId,
                "移行データ（実績なし）", Tomorrow.AddDays(-1), DateTimeOffset.UtcNow);
            db.InspectionSchedules.Add(legacy);
            await db.SaveChangesAsync();
            legacyId = legacy.Id;
        }

        var notStarted = await ctx.Admin.GetJsonAsync<PagedResult<ScheduleDto>>($"/api/v1/schedules?equipmentId={ctx.EquipmentId}&status=NotStarted");
        Assert.Equal(2, notStarted.TotalCount);
        var legacyRow = Assert.Single(notStarted.Items, x => x.Id == legacyId);
        Assert.Null(legacyRow.InspectionId);
        Assert.Equal(InspectionStatus.NotStarted, legacyRow.InspectionStatus);
    }

    [Fact] // WEB-MEM-001 / WEB-ADM-011：月カレンダー
    public async Task Calendar_counts_per_day()
    {
        var ctx = await Arrange.CreateAsync(api);
        await ReadAsync<ScheduleDto>(await ctx.Admin.PostAsync("/api/v1/schedules", ctx.Body(Tomorrow.AddDays(10))), HttpStatusCode.Created);

        var from = Tomorrow.AddDays(10);
        var days = await ctx.Admin.GetJsonAsync<List<ScheduleCalendarDay>>(
            $"/api/v1/schedules/calendar?from={from:yyyy-MM-dd}&to={from:yyyy-MM-dd}&assignedOperatorId={ctx.InspectorId}");
        var day = Assert.Single(days);
        Assert.True(day.Total >= 1 && day.NotStarted >= 1);

        await AssertProblemAsync(
            await ctx.Admin.GetAsync($"/api/v1/schedules/calendar?from={from:yyyy-MM-dd}&to={from.AddDays(62):yyyy-MM-dd}"),
            HttpStatusCode.UnprocessableEntity, "validation_failed");
    }

    private sealed record MeResponse(Guid OperatorId, string LoginId, string DisplayName, string? Role);

    /// <summary>テストごとに専用の工場・場所・設備（AirCompressor）を作り、デモの有効テンプレートと inspector2 を使う。</summary>
    private sealed class Arrange
    {
        public required ApiSession Admin { get; init; }

        public required Guid LocationId { get; init; }

        public required Guid EquipmentId { get; init; }

        public required string EquipmentCode { get; init; }

        public required Guid TemplateId { get; init; }

        public required Guid InspectorId { get; init; }

        public static async Task<Arrange> CreateAsync(ApiFixture api)
        {
            var admin = await api.LoginAsync("admin");
            var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var site = await ReadAsync<FactorySiteDto>(
                await admin.PostAsync("/api/v1/factory-sites", new { code = "S-" + suffix, name = "予定テスト工場" }), HttpStatusCode.Created);
            var location = await ReadAsync<LocationDto>(
                await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "L1", name = "機械室" }), HttpStatusCode.Created);
            var equipmentCode = "AC-" + suffix;
            var equipment = await ReadAsync<EquipmentDto>(
                await admin.PostAsync("/api/v1/equipments", new { locationId = location.Id, equipmentCode, name = "予定テスト設備", equipmentType = "AirCompressor" }),
                HttpStatusCode.Created);
            var inspectors = await admin.GetJsonAsync<PagedResult<OperatorDto>>("/api/v1/operators?q=inspector2&role=Inspector");

            var arrange = new Arrange
            {
                Admin = admin,
                LocationId = location.Id,
                EquipmentId = equipment.Id,
                EquipmentCode = equipment.EquipmentCode,
                TemplateId = Guid.Empty,
                InspectorId = Assert.Single(inspectors.Items).Id,
            };
            return new Arrange
            {
                Admin = admin,
                LocationId = location.Id,
                EquipmentId = equipment.Id,
                EquipmentCode = equipment.EquipmentCode,
                TemplateId = await arrange.FindActiveTemplateAsync("AIR-COMPRESSOR-DAILY"),
                InspectorId = arrange.InspectorId,
            };
        }

        public object Body(DateOnly date, Guid? templateId = null, Guid? operatorId = null, string? notes = null) => new
        {
            scheduledDate = date.ToString("yyyy-MM-dd"),
            equipmentId = EquipmentId,
            inspectionTemplateId = templateId ?? TemplateId,
            assignedOperatorId = operatorId ?? InspectorId,
            notes,
        };

        public async Task<Guid> FindActiveTemplateAsync(string code)
        {
            var templates = await Admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>($"/api/v1/templates?templateCode={code}&activeOnly=true");
            return Assert.Single(templates.Items).Id;
        }
    }
}
