using System.Net;
using FacilityInspection.Application.AuditLogs;
using FacilityInspection.Application.Common;
using FacilityInspection.Application.Dashboard;
using FacilityInspection.Application.Inspections;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Inspections;
using static FacilityInspection.IntegrationTests.ApiSession;

namespace FacilityInspection.IntegrationTests;

/// <summary>
/// 管理者向け API の集計・絞り込みの正しさ（WEB-ADM-001 / 004～006 / 013）と、API を通した入力の境界値。
/// テストコレクション内は順に実行されるため、件数は「前後の差」や「他のデータがない日付」で確かめる。
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminApiTests(ApiFixture api)
{
    [Fact] // ダッシュボードの当日集計・進捗率・承認待ち・差戻し・異常が、点検の進み具合どおりに変わる
    public async Task Dashboard_follows_the_inspection_lifecycle()
    {
        // デモデータ（今日+14日まで）と重ならない日。異常の集計期間（その日から29日前まで）にも他のデータはない
        var day = TestScenario.Today.AddDays(60 + Random.Shared.Next(0, 200));
        var admin = await api.LoginAsync("admin");
        var inspector = await api.LoginAsync("inspector2");
        var url = $"/api/v1/dashboard?date={day:yyyy-MM-dd}";
        var before = await admin.GetJsonAsync<DashboardDto>(url);
        Assert.Equal(0, before.Today.Total);

        var a = await TestScenario.CreateScheduleAsync(admin, day);
        var b = await TestScenario.CreateScheduleAsync(admin, day);
        var created = await admin.GetJsonAsync<DashboardDto>(url);
        Assert.Equal(new DaySummary(2, 2, 0, 0, 0, 0, 0m), created.Today);

        var startedA = await TestScenario.StartAsync(inspector, a);
        var inProgress = await admin.GetJsonAsync<DashboardDto>(url);
        Assert.Equal(1, inProgress.Today.InProgress);
        Assert.Equal(1, inProgress.Today.NotStarted);

        // A は異常あり（吐出圧力 0.85）で完了、B は正常で完了
        var completedA = await TestScenario.FillAndCompleteAsync(inspector, startedA, pressure: 0.85m);
        var startedB = await TestScenario.StartAsync(inspector, b);
        var completedB = await TestScenario.FillAndCompleteAsync(inspector, startedB);
        var completed = await admin.GetJsonAsync<DashboardDto>(url);
        Assert.Equal(new DaySummary(2, 0, 0, 2, 0, 0, 1m), completed.Today);
        Assert.Equal(before.ApprovalPending + 2, completed.ApprovalPending);
        Assert.Equal(new AbnormalSummary(day.AddDays(-29), day, 1, 1), completed.Abnormal);
        Assert.Contains(completed.RecentAbnormal, x => x.InspectionId == startedA.Id);

        // A を承認、B を差戻し
        await ReadAsync<InspectionStateResponse>(
            await admin.PostAsync($"/api/v1/inspections/{startedA.Id}/approve", new { expectedRevision = completedA.Revision }), HttpStatusCode.OK);
        await ReadAsync<InspectionStateResponse>(
            await admin.PostAsync($"/api/v1/inspections/{startedB.Id}/return", new { expectedRevision = completedB.Revision, reason = "写真を追加してください" }),
            HttpStatusCode.OK);
        var reviewed = await admin.GetJsonAsync<DashboardDto>(url);
        Assert.Equal(new DaySummary(2, 0, 0, 0, 1, 1, 0.5m), reviewed.Today);
        Assert.Equal(before.ApprovalPending, reviewed.ApprovalPending);
        Assert.Equal(before.AwaitingRework + 1, reviewed.AwaitingRework);
        Assert.Equal(1, reviewed.Abnormal.ResultCount); // 承認しても異常の記録は集計に残る

        // 推移は指定日数ぶん、最後が指定日
        var trend = await admin.GetJsonAsync<DashboardDto>($"{url}&trendDays=14");
        Assert.Equal(14, trend.Trend.Count);
        Assert.Equal(day, trend.Trend[^1].Date);
        Assert.Equal(2, trend.Trend[^1].Total);
    }

    [Fact] // デモデータの期限切れ（未実施 2 件）と差戻し中（2 件）が今日の集計に出る
    public async Task Dashboard_today_reflects_overdue_and_returned_demo_data()
    {
        var admin = await api.LoginAsync("admin");
        var today = await admin.GetJsonAsync<DashboardDto>("/api/v1/dashboard");
        Assert.Equal(TestScenario.Today, today.Date);
        Assert.True(today.OverdueNotStarted >= 2, $"OverdueNotStarted={today.OverdueNotStarted}");
        Assert.True(today.AwaitingRework >= 2, $"AwaitingRework={today.AwaitingRework}");
        Assert.True(today.Today.Total >= 4);
        Assert.True(today.PendingApprovals.Count is > 0 and <= 5);
    }

    [Fact] // 操作履歴：期間・操作者・並び順・ページ送り・入力チェック
    public async Task Audit_logs_filter_by_period_and_operator_and_page()
    {
        var admin = await api.LoginAsync("admin");
        var operators = await admin.GetJsonAsync<PagedResult<OperatorDto>>("/api/v1/operators?q=inspector1");
        var inspector1 = Assert.Single(operators.Items, o => o.LoginId == "inspector1");

        // デモデータは過去4週間ぶんの操作を実際の日時で持つ
        var from = TestScenario.Today.AddDays(-14);
        var to = TestScenario.Today.AddDays(-7);
        var period = await admin.GetJsonAsync<PagedResult<AuditLogDto>>(
            $"/api/v1/audit-logs?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&operatorId={inspector1.Id}&pageSize=100");
        Assert.NotEmpty(period.Items);
        var jst = TimeSpan.FromHours(9);
        Assert.All(period.Items, x =>
        {
            Assert.Equal(inspector1.Id, x.OperatorId);
            var day = DateOnly.FromDateTime(x.OccurredAtUtc.ToOffset(jst).DateTime);
            Assert.InRange(day, from, to);
        });

        // 並び順：既定は新しい順、occurredAsc で古い順
        var desc = period.Items.Select(x => x.OccurredAtUtc).ToList();
        Assert.Equal(desc.OrderByDescending(x => x).ToList(), desc);
        var asc = await admin.GetJsonAsync<PagedResult<AuditLogDto>>(
            $"/api/v1/audit-logs?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&operatorId={inspector1.Id}&pageSize=100&sort=occurredAsc");
        Assert.Equal(desc.OrderBy(x => x).ToList(), asc.Items.Select(x => x.OccurredAtUtc).ToList());

        // ページ送り：1ページ目と2ページ目は重ならず、合計件数は同じ
        var page1 = await admin.GetJsonAsync<PagedResult<AuditLogDto>>($"/api/v1/audit-logs?actionType=InspectionComplete&page=1");
        var page2 = await admin.GetJsonAsync<PagedResult<AuditLogDto>>($"/api/v1/audit-logs?actionType=InspectionComplete&page=2");
        Assert.Equal(10, page1.Items.Count);
        Assert.Equal(page1.TotalCount, page2.TotalCount);
        Assert.Empty(page1.Items.Select(x => x.Id).Intersect(page2.Items.Select(x => x.Id)));
        Assert.All(page1.Items.Concat(page2.Items), x => Assert.Equal(AuditActionType.InspectionComplete, x.ActionType));

        // 入力チェック
        await AssertProblemAsync(
            await admin.GetAsync($"/api/v1/audit-logs?from={to:yyyy-MM-dd}&to={from:yyyy-MM-dd}"), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        await AssertProblemAsync(await admin.GetAsync("/api/v1/audit-logs?pageSize=101"), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        await AssertProblemAsync(await admin.GetAsync("/api/v1/audit-logs?page=0"), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/audit-logs?pageSize=100")).StatusCode);
    }

    [Fact] // 異常一覧・承認待ち一覧：完了した点検の異常が出て、承認待ちは古い完了順
    public async Task Abnormal_and_approval_pending_lists()
    {
        var admin = await api.LoginAsync("admin");
        var inspector = await api.LoginAsync("inspector2");
        var schedule = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(1));
        var started = await TestScenario.StartAsync(inspector, schedule);
        await TestScenario.FillAndCompleteAsync(inspector, started, pressure: 0.55m);

        var abnormal = await admin.GetJsonAsync<PagedResult<AbnormalResultDto>>($"/api/v1/inspections/abnormal?equipmentId={schedule.EquipmentId}");
        var row = Assert.Single(abnormal.Items);
        Assert.Equal("吐出圧力", row.ItemName);
        Assert.Equal(0.55m, row.NumericValue);

        var pending = await admin.GetJsonAsync<PagedResult<InspectionListItemDto>>("/api/v1/inspections/approval-pending?pageSize=100");
        Assert.Contains(pending.Items, x => x.InspectionId == started.Id);
        var completedAt = pending.Items.Select(x => x.CompletedAtUtc).ToList();
        Assert.Equal(completedAt.OrderBy(x => x).ToList(), completedAt);
        Assert.All(pending.Items, x => Assert.Equal(InspectionStatus.Completed, x.Status));
    }

    [Theory] // API を通した文字数の境界：上限ちょうどは登録でき、1文字超えると 422
    [InlineData(20, HttpStatusCode.Created)]
    [InlineData(21, HttpStatusCode.UnprocessableEntity)]
    public async Task Factory_site_code_length_boundary(int length, HttpStatusCode expected)
    {
        var admin = await api.LoginAsync("admin");
        var code = (Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"))[..length];
        var response = await admin.PostAsync("/api/v1/factory-sites", new { code, name = "境界値" });
        if (expected == HttpStatusCode.Created)
        {
            var site = await ReadAsync<FactorySiteDto>(response, HttpStatusCode.Created);
            Assert.Equal(code.ToUpperInvariant(), site.Code);
        }
        else
        {
            await AssertProblemAsync(response, expected, ErrorCodes.ValidationFailed);
        }
    }

    [Fact] // 下書きのコメントは 1000 文字まで、予定の備考は 500 文字まで、過去日の予定は不可
    public async Task Draft_comment_and_schedule_notes_boundaries()
    {
        var admin = await api.LoginAsync("admin");
        var inspector = await api.LoginAsync("inspector2");
        var schedule = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(2));
        var started = await TestScenario.StartAsync(inspector, schedule);

        object Draft(long revision, string comment) => new
        {
            expectedRevision = revision,
            items = started.Results.Select(r => new
            {
                templateItemId = r.TemplateItemId,
                checkValue = (bool?)null,
                numericValue = (decimal?)null,
                textValue = (string?)null,
                comment = r.ItemName == "外観・異音" ? comment : null,
            }).ToArray(),
        };

        var ok = await ReadAsync<InspectionStateResponse>(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(started.Revision, new string('あ', 1000))), HttpStatusCode.OK);
        await AssertProblemAsync(
            await inspector.PutAsync($"/api/v1/inspections/{started.Id}/draft", Draft(ok.Revision, new string('あ', 1001))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);

        // 予定の備考（既存の予定の変更で確認：開始前の予定が必要なので新しく作る）
        var other = await TestScenario.CreateScheduleAsync(admin, TestScenario.Today.AddDays(3));
        object Update(string notes, DateOnly date) => new
        {
            scheduledDate = date.ToString("yyyy-MM-dd"),
            equipmentId = other.EquipmentId,
            inspectionTemplateId = other.InspectionTemplateId,
            assignedOperatorId = other.AssignedOperatorId,
            notes,
        };
        await AssertProblemAsync(
            await admin.PutAsync($"/api/v1/schedules/{other.Id}", Update(new string('あ', 501), other.ScheduledDate)),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        await AssertProblemAsync(
            await admin.PutAsync($"/api/v1/schedules/{other.Id}", Update("", TestScenario.Today.AddDays(-1))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PutAsync($"/api/v1/schedules/{other.Id}", Update(new string('あ', 500), other.ScheduledDate))).StatusCode);
    }
}
