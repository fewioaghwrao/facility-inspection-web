using System.Net;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using FacilityInspection.Application.Schedules;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>点検の一連の流れ（AC-04～AC-10、DB-06、API-10）。デモの AIR-COMPRESSOR-DAILY テンプレートを使う。</summary>
[Collection(ApiCollection.Name)]
public sealed class InspectionApiTests(ApiFixture api)
{
    private static readonly DateOnly Tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9)).AddDays(1);

    [Fact] // AC-05～AC-09：開始→下書き→完了→差戻し→再開→完了→承認
    public async Task Full_inspection_lifecycle()
    {
        var ctx = await Arrange.CreateAsync(api);
        var inspector = await api.LoginAsync("inspector2");

        var started = await ReadAsync<InspectionDetailDto>(
            await inspector.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = ctx.Schedule.InspectionRevision }),
            HttpStatusCode.OK);
        Assert.Equal(InspectionStatus.InProgress, started.Status);
        Assert.Equal(2, started.Revision);
        Assert.Equal(new[] { "外観・異音", "吐出圧力", "ドレン排出", "特記事項" }, started.Results.Select(r => r.ItemName));
        var pressure = started.Results.Single(r => r.ItemName == "吐出圧力");
        Assert.Equal(0.60m, pressure.MinimumValue);
        Assert.Equal(0.80m, pressure.MaximumValue);
        Assert.False(started.Results.Single(r => r.ItemName == "特記事項").IsRequired);

        // 再開（実施中）は変更なしで同じ Revision
        var resumed = await ReadAsync<InspectionDetailDto>(await inspector.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { }), HttpStatusCode.OK);
        Assert.Equal(2, resumed.Revision);

        // AC-05：必須未入力でも下書きでき、完了は 422
        var empty = await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, started.Revision)), HttpStatusCode.OK);
        Assert.Equal(3, empty.Revision);
        await AssertProblemAsync(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = empty.Revision }),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        // AC-06：型の不一致・重複は 422
        await AssertProblemAsync(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, empty.Revision, appearance: true, pressureCheck: true)),
            HttpStatusCode.UnprocessableEntity, "validation_failed");
        var dup = Draft(started, empty.Revision, appearance: true);
        await AssertProblemAsync(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", dup with { Items = [.. dup.Items, dup.Items[0]] }),
            HttpStatusCode.UnprocessableEntity, "validation_failed");

        // AC-07：閾値外は異常、テキストは異常にしない
        var saved = await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft",
                Draft(started, empty.Revision, appearance: true, pressure: 0.85m, drain: true, note: "異音あり")),
            HttpStatusCode.OK);
        var detail = await inspector.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
        Assert.True(detail.Results.Single(r => r.ItemName == "吐出圧力").IsAbnormal);
        Assert.False(detail.Results.Single(r => r.ItemName == "特記事項").IsAbnormal);
        Assert.Equal(1, detail.AbnormalCount);

        var completed = await ReadAsync<InspectionStateResponse>(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = saved.Revision }), HttpStatusCode.OK);
        Assert.Equal(InspectionStatus.Completed, completed.Status);
        await AssertProblemAsync(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, completed.Revision, appearance: true)),
            HttpStatusCode.Conflict, "invalid_transition");

        // 管理者：承認待ち・異常一覧に出る
        var pending = await ctx.Admin.GetJsonAsync<PagedResult<InspectionListItemDto>>($"/api/v1/inspections/approval-pending?equipmentId={ctx.EquipmentId}");
        Assert.Equal(started.Id, Assert.Single(pending.Items).InspectionId);
        var abnormal = await ctx.Admin.GetJsonAsync<PagedResult<AbnormalResultDto>>($"/api/v1/inspections/abnormal?equipmentId={ctx.EquipmentId}");
        var abnormalRow = Assert.Single(abnormal.Items);
        Assert.Equal("吐出圧力", abnormalRow.ItemName);
        Assert.Equal(0.85m, abnormalRow.NumericValue);

        // AC-09：差戻し理由は 1～500 文字
        await AssertProblemAsync(
            await ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/return", new { expectedRevision = completed.Revision, reason = " " }),
            HttpStatusCode.UnprocessableEntity, "validation_failed");
        await AssertProblemAsync(
            await ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/return", new { expectedRevision = completed.Revision, reason = new string('あ', 501) }),
            HttpStatusCode.UnprocessableEntity, "validation_failed");
        var returned = await ReadAsync<InspectionStateResponse>(
            await ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/return", new { expectedRevision = completed.Revision, reason = "吐出圧力を再測定してください" }),
            HttpStatusCode.OK);
        Assert.Equal(InspectionStatus.Returned, returned.Status);

        // AC-08：Returned → InProgress（結果は保持）→ 修正して完了 → 承認
        var restarted = await ReadAsync<InspectionDetailDto>(
            await inspector.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = returned.Revision }), HttpStatusCode.OK);
        Assert.Equal(InspectionStatus.InProgress, restarted.Status);
        Assert.Equal("吐出圧力を再測定してください", restarted.ReturnReason);
        Assert.Equal(0.85m, restarted.Results.Single(r => r.ItemName == "吐出圧力").NumericValue);

        var fixedDraft = await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, restarted.Revision, appearance: true, pressure: 0.72m, drain: true)),
            HttpStatusCode.OK);
        var completedAgain = await ReadAsync<InspectionStateResponse>(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = fixedDraft.Revision }), HttpStatusCode.OK);
        var approved = await ReadAsync<InspectionStateResponse>(
            await ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/approve", new { expectedRevision = completedAgain.Revision }), HttpStatusCode.OK);
        Assert.Equal(InspectionStatus.Approved, approved.Status);
        await AssertProblemAsync(
            await ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/approve", new { expectedRevision = approved.Revision }),
            HttpStatusCode.Conflict, "invalid_transition");

        // 承認後は異常が解消されているので異常一覧から消える（最新の結果で判定）
        var abnormalAfter = await ctx.Admin.GetJsonAsync<PagedResult<AbnormalResultDto>>($"/api/v1/inspections/abnormal?equipmentId={ctx.EquipmentId}");
        Assert.Equal(0, abnormalAfter.TotalCount);

        // 監査ログ：開始・下書き・完了・差戻し・再開・承認が同じ点検に記録されている
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        var actions = await db.AuditLogs.Where(a => a.EntityId == started.Id).Select(a => a.ActionType).ToListAsync();
        Assert.Contains(AuditActionType.InspectionStart, actions);
        Assert.Contains(AuditActionType.DraftSave, actions);
        Assert.Contains(AuditActionType.InspectionComplete, actions);
        Assert.Contains(AuditActionType.ReturnForCorrection, actions);
        Assert.Contains(AuditActionType.InspectionResume, actions);
        Assert.Contains(AuditActionType.Approve, actions);
    }

    [Fact] // 誤って開始した点検の取消
    public async Task Cancel_start_returns_inspection_to_not_started()
    {
        var ctx = await Arrange.CreateAsync(api);
        var inspector = await api.LoginAsync("inspector2");
        var started = await ReadAsync<InspectionDetailDto>(
            await inspector.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = ctx.Schedule.InspectionRevision }),
            HttpStatusCode.OK);

        // 古い Revision は 409、管理者は 403
        await AssertProblemAsync(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/cancel-start", new { expectedRevision = started.Revision - 1 }),
            HttpStatusCode.Conflict, "stale_revision");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/cancel-start", new { expectedRevision = started.Revision })).StatusCode);

        var cancelled = await ReadAsync<InspectionStateResponse>(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/cancel-start", new { expectedRevision = started.Revision }),
            HttpStatusCode.OK);
        Assert.Equal(InspectionStatus.NotStarted, cancelled.Status);
        var detail = await inspector.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
        Assert.Empty(detail.Results);
        Assert.Null(detail.StartedAtUtc);

        // 再開始でき、入力を保存した後は取り消せない
        var again = await ReadAsync<InspectionDetailDto>(
            await inspector.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = cancelled.Revision }),
            HttpStatusCode.OK);
        Assert.Equal(4, again.Results.Count);
        var saved = await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{again.Id}/draft", Draft(again, again.Revision, appearance: true)), HttpStatusCode.OK);
        await AssertProblemAsync(
            await inspector.PostAsync($"/api/v1/inspections/{again.Id}/cancel-start", new { expectedRevision = saved.Revision }),
            HttpStatusCode.Conflict, "invalid_transition");

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == started.Id && a.ActionType == AuditActionType.InspectionStartCancel));
    }

    [Fact] // AC-04：他人の点検は開始・保存・完了できない／Manager は実施できない
    public async Task Only_the_assigned_inspector_can_work_on_it()
    {
        var ctx = await Arrange.CreateAsync(api);
        var other = await api.LoginAsync("inspector1");
        await AssertProblemAsync(
            await other.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = 1 }), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(
            await ctx.Admin.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = 1 }), HttpStatusCode.Forbidden, "forbidden");

        var owner = await api.LoginAsync("inspector2");
        var started = await ReadAsync<InspectionDetailDto>(
            await owner.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = 1 }), HttpStatusCode.OK);

        await AssertProblemAsync(await other.GetAsync($"/api/v1/inspections/{started.Id}"), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(
            await other.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, started.Revision)), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(
            await other.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = started.Revision }), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(
            await ctx.Admin.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, started.Revision)), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblemAsync(
            await owner.PostAsync($"/api/v1/inspections/{started.Id}/approve", new { expectedRevision = started.Revision }), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblemAsync(await owner.GetAsync("/api/v1/inspections/approval-pending"), HttpStatusCode.Forbidden, "forbidden");

        // 担当点検一覧には自分の分だけ
        var mine = await owner.GetJsonAsync<PagedResult<InspectionListItemDto>>("/api/v1/inspections?status=InProgress&pageSize=100");
        Assert.Contains(mine.Items, x => x.InspectionId == started.Id);
        Assert.All(mine.Items, x => Assert.Equal(started.AssignedOperatorId, x.AssignedOperatorId));
        var otherList = await other.GetJsonAsync<PagedResult<InspectionListItemDto>>("/api/v1/inspections?status=InProgress&pageSize=100");
        Assert.DoesNotContain(otherList.Items, x => x.InspectionId == started.Id);

        // 開始済みの予定は変更できない
        await AssertProblemAsync(
            await ctx.Admin.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/cancel", new { }), HttpStatusCode.Conflict, "schedule_locked");
    }

    [Fact] // AC-10 / DB-06：古い Revision の保存は 409、先行した更新は上書きされない
    public async Task Concurrent_drafts_with_same_revision_only_one_wins()
    {
        var ctx = await Arrange.CreateAsync(api);
        var deviceA = await api.LoginAsync("inspector2");
        var deviceB = await api.LoginAsync("inspector2");
        var started = await ReadAsync<InspectionDetailDto>(
            await deviceA.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = 1 }), HttpStatusCode.OK);

        var responses = await Task.WhenAll(
            deviceA.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, started.Revision, appearance: true, pressure: 0.70m)),
            deviceB.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, started.Revision, appearance: false, pressure: 0.99m)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
        await AssertProblemAsync(loser, HttpStatusCode.Conflict, "stale_revision");

        var detail = await deviceA.GetJsonAsync<InspectionDetailDto>($"/api/v1/inspections/{started.Id}");
        Assert.Equal(started.Revision + 1, detail.Revision);
        var winnerIsA = responses[0].StatusCode == HttpStatusCode.OK;
        Assert.Equal(winnerIsA ? 0.70m : 0.99m, detail.Results.Single(r => r.ItemName == "吐出圧力").NumericValue);
    }

    [Fact] // API-10：承認と差戻しを同時に実行しても片方のみ成功
    public async Task Concurrent_approve_and_return_only_one_wins()
    {
        var ctx = await Arrange.CreateAsync(api);
        var inspector = await api.LoginAsync("inspector2");
        var started = await ReadAsync<InspectionDetailDto>(
            await inspector.PostAsync($"/api/v1/schedules/{ctx.Schedule.Id}/start", new { expectedRevision = 1 }), HttpStatusCode.OK);
        var saved = await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started, started.Revision, appearance: true, pressure: 0.7m, drain: true)),
            HttpStatusCode.OK);
        var completed = await ReadAsync<InspectionStateResponse>(
            await inspector.PostAsync($"/api/v1/inspections/{started.Id}/complete", new { expectedRevision = saved.Revision }), HttpStatusCode.OK);

        var managerB = await api.LoginAsync("admin");
        var responses = await Task.WhenAll(
            ctx.Admin.PostAsync($"/api/v1/inspections/{started.Id}/approve", new { expectedRevision = completed.Revision }),
            managerB.PostAsync($"/api/v1/inspections/{started.Id}/return", new { expectedRevision = completed.Revision, reason = "再確認" }));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact] // WEB-ADM-004：未実施一覧
    public async Task Not_started_worklist_contains_new_schedule()
    {
        var ctx = await Arrange.CreateAsync(api);
        var list = await ctx.Admin.GetJsonAsync<PagedResult<InspectionListItemDto>>($"/api/v1/inspections/not-started?equipmentId={ctx.EquipmentId}");
        var item = Assert.Single(list.Items);
        Assert.Equal(ctx.Schedule.Id, item.ScheduleId);
        Assert.Equal(InspectionStatus.NotStarted, item.Status);
        Assert.Equal(5, list.PageSize);
    }

    /// <summary>全項目スナップショットの下書き本文を作る（未指定の値は null）。</summary>
    private static DraftBody Draft(
        InspectionDetailDto inspection,
        long revision,
        bool? appearance = null,
        decimal? pressure = null,
        bool? drain = null,
        string? note = null,
        bool? pressureCheck = null)
    {
        Guid Id(string name) => inspection.Results.Single(r => r.ItemName == name).TemplateItemId;
        return new DraftBody(revision,
        [
            new { templateItemId = Id("外観・異音"), checkValue = appearance, numericValue = (decimal?)null, textValue = (string?)null, comment = (string?)null },
            new { templateItemId = Id("吐出圧力"), checkValue = pressureCheck, numericValue = pressure, textValue = (string?)null, comment = (string?)null },
            new { templateItemId = Id("ドレン排出"), checkValue = drain, numericValue = (decimal?)null, textValue = (string?)null, comment = (string?)null },
            new { templateItemId = Id("特記事項"), checkValue = (bool?)null, numericValue = (decimal?)null, textValue = note, comment = (string?)null },
        ]);
    }

    private sealed record DraftBody(long ExpectedRevision, object[] Items);

    private sealed class Arrange
    {
        public required ApiSession Admin { get; init; }

        public required Guid EquipmentId { get; init; }

        public required ScheduleDto Schedule { get; init; }

        public static async Task<Arrange> CreateAsync(ApiFixture api)
        {
            var admin = await api.LoginAsync("admin");
            var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var site = await ReadAsync<FactorySiteDto>(
                await admin.PostAsync("/api/v1/factory-sites", new { code = "I-" + suffix, name = "点検テスト工場" }), HttpStatusCode.Created);
            var location = await ReadAsync<LocationDto>(
                await admin.PostAsync("/api/v1/locations", new { factorySiteId = site.Id, code = "L1", name = "機械室" }), HttpStatusCode.Created);
            var equipment = await ReadAsync<EquipmentDto>(
                await admin.PostAsync("/api/v1/equipments", new { locationId = location.Id, equipmentCode = "IAC-" + suffix, name = "点検テスト設備", equipmentType = "AirCompressor" }),
                HttpStatusCode.Created);
            var template = Assert.Single((await admin.GetJsonAsync<PagedResult<TemplateSummaryDto>>(
                "/api/v1/templates?templateCode=AIR-COMPRESSOR-DAILY&activeOnly=true")).Items);
            var inspector = Assert.Single((await admin.GetJsonAsync<PagedResult<OperatorDto>>(
                "/api/v1/operators?q=inspector2&role=Inspector")).Items);
            var schedule = await ReadAsync<ScheduleDto>(
                await admin.PostAsync("/api/v1/schedules", new
                {
                    scheduledDate = Tomorrow.ToString("yyyy-MM-dd"),
                    equipmentId = equipment.Id,
                    inspectionTemplateId = template.Id,
                    assignedOperatorId = inspector.Id,
                }),
                HttpStatusCode.Created);
            return new Arrange { Admin = admin, EquipmentId = equipment.Id, Schedule = schedule };
        }
    }
}
