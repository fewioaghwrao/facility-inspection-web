using System.Text.Json;
using System.Text.Json.Nodes;
using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Controls;
using FacilityInspection.Desktop.ViewModels.Admin;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.Tests;

public class DashboardTests : VmTest
{
    [Fact]
    public async Task Loads_AndShowsProgressMetricsAndTrend()
    {
        Server.On("GET", "/dashboard", T.Dashboard(Today, notStarted: 3, approved: 1, abnormal: 2) with { OverdueNotStarted = 4 });
        var vm = new DashboardViewModel(Manager());

        await vm.OnNavigatedToAsync();

        Assert.Equal("2026-12-15", Server.Single("GET", "/dashboard").Q("date"));
        Assert.Equal("今日の点検状況", vm.Heading);
        Assert.Equal("25%", vm.RateText);
        Assert.Equal("予定 4件のうち 実施済み 1件", vm.RateNote);
        Assert.Equal(new[] { 1, 0, 0, 0, 3 }, vm.Segments.Select(s => s.Count).ToArray());
        Assert.Equal(new[] { "承認待ち", "期限超過の未実施", "差戻し中", "異常" }, vm.Metrics.Select(m => m.Label).ToArray());
        Assert.True(vm.Metrics[1].IsAlert);
        Assert.True(vm.Metrics[3].IsAlert);
        Assert.False(vm.Metrics[0].IsAlert);
        Assert.Equal(96, vm.Trend.Single().TotalHeight);
        Assert.Equal(24, vm.Trend.Single().DoneHeight);
        Assert.True(vm.HasNoPendingApprovals);
    }

    [Fact]
    public async Task DayNavigation_ChangesQuery()
    {
        Server.On("GET", "/dashboard", T.Dashboard(Today));
        var vm = new DashboardViewModel(Manager());
        await vm.OnNavigatedToAsync();

        await vm.PrevDayCommand.ExecuteAsync();

        Assert.Equal("2026-12-14", Server.To("GET", "/dashboard").Last().Q("date"));
        Assert.Equal("12月14日（月）の点検状況", vm.Heading);
        Assert.True(vm.IsNotToday);
        await vm.TodayCommand.ExecuteAsync();
        Assert.False(vm.IsNotToday);
    }

    [Fact]
    public async Task AutoRefresh_RunsEveryMinute_OnlyWhileVisible()
    {
        Server.On("GET", "/dashboard", T.Dashboard(Today));
        var vm = new DashboardViewModel(Manager());
        await vm.OnNavigatedToAsync();
        var timer = ManualTimer.All.Single();
        Assert.Equal(TimeSpan.FromSeconds(60), timer.Interval);

        ManualTimer.FireAll();
        await Eventually(() => Server.To("GET", "/dashboard").Count() == 2);

        vm.OnNavigatedFrom();
        Assert.False(timer.IsRunning);
        ManualTimer.FireAll();
        await Task.Delay(30);
        Assert.Equal(2, Server.To("GET", "/dashboard").Count());
    }

    [Fact]
    public async Task NoPlans_ShowsEmptyProgress()
    {
        Server.On("GET", "/dashboard", T.Dashboard(Today, notStarted: 0, approved: 0) with { Today = new DaySummary(0, 0, 0, 0, 0, 0, null) });
        var vm = new DashboardViewModel(Manager());
        await vm.ReloadAsync();
        Assert.True(vm.HasNoPlans);
        Assert.False(vm.HasPlans);
        Assert.Equal("—", vm.RateText);
    }

    [Fact]
    public async Task MetricAndRows_NavigateToLists()
    {
        var inspectionId = Guid.NewGuid();
        Server.On("GET", "/dashboard", T.Dashboard(Today) with { PendingApprovals = [T.Item(inspectionId, abnormal: 1)] });
        var vm = new DashboardViewModel(Manager());
        await vm.ReloadAsync();

        await vm.Metrics[0].OpenCommand.ExecuteAsync();
        Assert.Equal("approvals", Navigator.Last!.NavKey);

        await vm.PendingApprovals[0].OpenCommand.ExecuteAsync();
        var review = Assert.IsType<InspectionReviewViewModel>(Navigator.Last);
        Assert.Equal("‹ 承認待ちへ戻る", review.BackLabel);
        Assert.Equal("▲ 異常 1", vm.PendingApprovals[0].AbnormalText);
    }
}

public class WorklistTests : VmTest
{
    [Fact]
    public async Task Approvals_UseApprovalPendingEndpoint_AndOpenReview()
    {
        var id = Guid.NewGuid();
        Server.On("GET", "/factory-sites", T.Page(T.Site()));
        Server.On("GET", "/inspections/approval-pending", T.Page(T.Item(id)));
        var vm = InspectionWorklistViewModel.Approvals(Manager());

        await vm.OnNavigatedToAsync();

        Assert.Equal("承認待ち", vm.Title);
        Assert.False(vm.ShowStatusFilter);
        Assert.Contains("完了", vm.Rows[0].Sub2);
        await vm.Rows[0].OpenCommand.ExecuteAsync();
        Assert.Equal("approvals", Assert.IsType<InspectionReviewViewModel>(Navigator.Last).NavKey);
    }

    [Fact]
    public async Task NotStarted_DefaultsToToday_AndRowsCannotBeOpened()
    {
        Server.On("GET", "/factory-sites", T.Page<FactorySite>());
        Server.On("GET", "/inspections/not-started", T.Page(T.Item(null, InspectionStatus.NotStarted)));
        var vm = InspectionWorklistViewModel.NotStarted(Manager());

        await vm.OnNavigatedToAsync();

        var req = Server.Single("GET", "/inspections/not-started");
        Assert.Equal("2026-12-15", req.Q("to"));
        Assert.False(req.HasQ("from"));
        Assert.False(vm.Rows[0].CanOpen);
        Assert.True(vm.ShowNotStartedHint);
    }

    [Fact]
    public async Task AllInspections_StatusAndSiteFilters()
    {
        var site = T.Site("F2");
        Server.On("GET", "/factory-sites", T.Page(site));
        Server.On("GET", "/inspections", T.Page(3, 5, 20, T.Item(Guid.NewGuid())));
        var vm = InspectionWorklistViewModel.AllInspections(Manager(), InspectionStatus.Returned);
        await vm.OnNavigatedToAsync();
        Assert.Equal("Returned", Server.To("GET", "/inspections").Last().Q("status")); // ダッシュボードから状態を指定して開ける
        Assert.Equal("工場F2（F2）", vm.Filter.Sites[1].Label);

        vm.Filter.Site = vm.Filter.Sites[1];
        await Eventually(() => Server.To("GET", "/inspections").Last().HasQ("factorySiteId"));

        var last = Server.To("GET", "/inspections").Last();
        Assert.Equal((site.Id.ToString(), "1"), (last.Q("factorySiteId"), last.Q("page")));
        Assert.Equal("dateDesc", last.Q("sort"));
    }

    [Fact]
    public async Task Abnormal_ShowsValueWithRange_AndOpensReview()
    {
        var inspectionId = Guid.NewGuid();
        Server.On("GET", "/factory-sites", T.Page<FactorySite>());
        Server.On("GET", "/inspections/abnormal", T.Page(new AbnormalResult(Guid.NewGuid(), inspectionId, Today, Guid.NewGuid(), "AC-01", "コンプ", "機械室", "第1工場",
            "吐出圧力", InputType.Numeric, null, 0.95m, "MPa", 0.6m, 0.8m, "要確認", InspectionStatus.Completed, "点検 一郎", T.Now, 2)));
        var vm = new AbnormalListViewModel(Manager());

        await vm.OnNavigatedToAsync();

        var row = vm.Rows.Single();
        Assert.Equal("0.95 MPa（基準 0.6～0.8）", row.ValueText);
        Assert.EndsWith("・写真 2枚", row.Sub);
        Assert.Equal("コメント：要確認", row.Comment);
        await row.OpenCommand.ExecuteAsync();
        Assert.Equal("‹ 異常一覧へ戻る", Assert.IsType<InspectionReviewViewModel>(Navigator.Last).BackLabel);
    }
}

public class ReviewTests : VmTest
{
    private readonly Guid _id = Guid.NewGuid();

    private async Task<InspectionReviewViewModel> OpenAsync(InspectionDetail detail)
    {
        Server.On("GET", $"/inspections/{_id}", detail);
        Server.On("GET", "/audit-logs", T.Page(new AuditLog(Guid.NewGuid(), T.Now, T.MeId, "点検 一郎", AuditActionType.InspectionComplete, AuditEntityType.Inspection, _id, null, null, null, true, null)));
        var vm = new InspectionReviewViewModel(Manager(), _id, ReviewBack.Approvals);
        await vm.OnNavigatedToAsync();
        return vm;
    }

    [Fact]
    public async Task Completed_IsReviewable_WithResultsAndTrail()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5, T.Result(InputType.Numeric, "圧力", numeric: 0.9m, min: 0.6m, max: 0.8m) with { IsAbnormal = true }) with { AbnormalCount = 1 });

        Assert.True(vm.IsReviewable);
        Assert.Equal("異常が 1 件あります。", vm.ReviewWarning);
        var row = vm.Results.Single();
        Assert.Equal("0.9 MPa", row.ValueText);
        Assert.Equal("必須・基準 0.6～0.8 MPa", row.Meta);
        Assert.True(row.IsAbnormal);
        Assert.Equal("点検完了", vm.Trail.Rows.Single().Action);
        Assert.Equal($"entityId={_id}&pageSize=100&sort=occurredAsc", Server.Single("GET", "/audit-logs").Query);
    }

    [Fact]
    public async Task Approve_ConfirmsWithAbnormalWarning_AndSendsRevision()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5) with { AbnormalCount = 2 });
        Server.On("POST", $"/inspections/{_id}/approve", T.State(_id, InspectionStatus.Approved, 6));

        await vm.ApproveCommand.ExecuteAsync();

        Assert.Equal("異常が 2 件含まれています。", Dialogs.Last<ConfirmDialogViewModel>().Warning);
        AssertJson("""{"expectedRevision":5}""", Server.Single("POST", $"/inspections/{_id}/approve").Body);
        Assert.Equal("承認しました。", vm.Notice!.Text);
        Assert.Equal(2, Server.To("GET", $"/inspections/{_id}").Count()); // 結果を取り直す
    }

    [Fact]
    public async Task Approve_AfterAnotherManager_ShowsStaleNotice()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5));
        Server.Fail("POST", $"/inspections/{_id}/approve", 409, "invalid_transition", "承認待ちではありません。");

        await vm.ApproveCommand.ExecuteAsync();

        Assert.Equal(NoticeKind.Stale, vm.Notice!.Kind);
        Assert.StartsWith("この点検は他の操作で更新されています。", vm.Notice.Text);
    }

    [Fact]
    public async Task Return_RequiresReason_And422StaysInDialog()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5));
        Server.Fail("POST", $"/inspections/{_id}/return", 422, "validation_failed", "入力内容を確認してください。", new Dictionary<string, string[]> { ["reason"] = ["500文字以内で入力してください。"] });
        ReturnDialogViewModel? dialog = null;
        Dialogs.SubmitAfter<ReturnDialogViewModel>(d =>
        {
            dialog = d;
            return Task.CompletedTask;
        });

        await vm.ReturnCommand.ExecuteAsync();

        Assert.Equal("差戻し理由を入力してください。", dialog!.ErrorMessage); // 空のままでは送らない
        Assert.Empty(Server.To("POST", $"/inspections/{_id}/return"));

        dialog.Reason = "再測定";
        await dialog.SubmitCommand.ExecuteAsync();
        Assert.Equal("500文字以内で入力してください。", dialog.ReasonError);
        Assert.False(dialog.Result.IsCompleted);
    }

    [Fact]
    public async Task Return_Success_SendsTrimmedReason()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5));
        Server.On("POST", $"/inspections/{_id}/return", T.State(_id, InspectionStatus.Returned, 6));
        Dialogs.Submit<ReturnDialogViewModel>(d => d.Reason = "  測定条件を確認  ");

        await vm.ReturnCommand.ExecuteAsync();

        AssertJson("""{"expectedRevision":5,"reason":"測定条件を確認"}""", Server.Single("POST", $"/inspections/{_id}/return").Body);
        Assert.StartsWith("差し戻しました。", vm.Notice!.Text);
    }

    [Fact]
    public async Task Return_Conflict_ClosesDialog_AndShowsStaleNotice()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5));
        Server.Fail("POST", $"/inspections/{_id}/return", 409, "stale_revision");
        Dialogs.Submit<ReturnDialogViewModel>(d => d.Reason = "x");

        await vm.ReturnCommand.ExecuteAsync();

        Assert.True(Dialogs.Last<ReturnDialogViewModel>().Result.IsCompleted);
        Assert.Equal(NoticeKind.Stale, vm.Notice!.Kind);
    }

    [Fact]
    public void ReturnReason_LengthCounter()
    {
        var d = new ReturnDialogViewModel(Manager().Api, T.Detail(_id, InspectionStatus.Completed)) { Reason = new string('あ', 501) };
        Assert.Equal("担当者に表示されます。501／500文字", d.ReasonHint);
        Assert.Equal("500文字以内で入力してください。", d.ReasonError);
    }

    [Fact]
    public async Task CancelledSchedule_IsNotReviewable()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5) with { IsScheduleCancelled = true });
        Assert.False(vm.IsReviewable);
        Assert.True(vm.IsScheduleCancelled);
    }
}

public class ScheduleTests : VmTest
{
    private readonly Equipment _air = T.Equipment(EquipmentType.AirCompressor);
    private readonly Equipment _pump = T.Equipment(EquipmentType.CoolingWaterPump);
    private readonly TemplateSummary _airTpl = T.Template(EquipmentType.AirCompressor);
    private readonly TemplateSummary _pumpTpl1 = T.Template(EquipmentType.CoolingWaterPump);
    private readonly TemplateSummary _pumpTpl2 = T.Template(EquipmentType.CoolingWaterPump, version: 2);
    private readonly Operator _inspector = T.Operator();

    private void Options()
    {
        Server.On("GET", "/equipments", T.Page(_air, _pump));
        Server.On("GET", "/templates", T.Page(_airTpl, _pumpTpl1, _pumpTpl2));
        Server.On("GET", "/operators", T.Page(_inspector));
    }

    [Fact]
    public async Task Form_LoadsOnlyUsableOptions()
    {
        Options();
        var d = new ScheduleFormDialogViewModel(Manager(), null, Today.AddDays(-3), Today);

        await d.LoadOptionsAsync();

        Assert.Equal(Today.ToDateTime(TimeOnly.MinValue), d.Date); // 過去の日を開いていても当日にする
        Assert.Equal("InService", Server.Single("GET", "/equipments").Q("status"));
        Assert.Equal("true", Server.Single("GET", "/templates").Q("activeOnly"));
        var ops = Server.Single("GET", "/operators");
        Assert.Equal(("Inspector", "false"), (ops.Q("role"), ops.Q("includeInactive")));
        Assert.Equal(3, d.EquipmentOptions.Count);
        Assert.Single(d.TemplateOptions); // 設備を選ぶまで点検票は選べない
        Assert.Equal("先に設備を選んでください。", d.TemplateHint);
    }

    [Fact]
    public async Task Form_EquipmentChange_NarrowsTemplates()
    {
        Options();
        var d = new ScheduleFormDialogViewModel(Manager(), null, Today, Today);
        await d.LoadOptionsAsync();

        d.Equipment = Option.Find(d.EquipmentOptions, _air.Id.ToString());
        Assert.Equal(_airTpl.Id, d.Template!.AsGuid); // 合う版が1つなら自動で選ぶ
        Assert.Equal("エアコンプレッサーの有効な点検票", d.TemplateHint);

        d.Equipment = Option.Find(d.EquipmentOptions, _pump.Id.ToString());
        Assert.True(d.Template!.IsEmpty); // 合わない点検票は外す
        Assert.Equal(3, d.TemplateOptions.Count);
        Assert.False(d.NoMatchingTemplate);
    }

    [Fact]
    public async Task Form_RequiresAllFields_ThenPostsInput()
    {
        Options();
        var saved = T.Schedule(date: Today.AddDays(2));
        Server.On("POST", "/schedules", saved);
        var d = new ScheduleFormDialogViewModel(Manager(), null, Today, Today);
        await d.LoadOptionsAsync();

        await d.SubmitCommand.ExecuteAsync();
        Assert.Equal("予定日・設備・点検票・担当者を選んでください。", d.ErrorMessage);

        d.Date = new DateTime(2026, 12, 17);
        d.Equipment = Option.Find(d.EquipmentOptions, _air.Id.ToString());
        d.Inspector = Option.Find(d.InspectorOptions, _inspector.Id.ToString());
        d.Notes = "  ";
        await d.SubmitCommand.ExecuteAsync();

        var body = JsonNode.Parse(Server.Single("POST", "/schedules").Body!)!;
        Assert.Equal("2026-12-17", (string)body["scheduledDate"]!);
        Assert.Equal(_airTpl.Id.ToString(), (string)body["inspectionTemplateId"]!);
        Assert.Null(body["notes"]); // 空白だけの備考は null
        Assert.Equal(saved.Id, d.Saved!.Id);
    }

    [Fact]
    public async Task Form_DuplicateError_ShownInDialog()
    {
        Options();
        Server.Fail("POST", "/schedules", 409, "schedule_duplicate", "同じ設備・同じ日の有効な予定があります。");
        var d = new ScheduleFormDialogViewModel(Manager(), null, Today, Today);
        await d.LoadOptionsAsync();
        d.Equipment = Option.Find(d.EquipmentOptions, _air.Id.ToString());
        d.Inspector = Option.Find(d.InspectorOptions, _inspector.Id.ToString());

        await d.SubmitCommand.ExecuteAsync();

        Assert.Equal("同じ設備・同じ日の有効な予定があります。", d.ErrorMessage);
        Assert.False(d.Result.IsCompleted);
    }

    [Fact]
    public async Task Form_Edit_KeepsEquipmentThatIsNoLongerInService()
    {
        Options();
        var retiredId = Guid.NewGuid();
        var s = T.Schedule(equipmentId: retiredId, templateId: _airTpl.Id, operatorId: _inspector.Id, date: Today.AddDays(1));
        Server.On("PUT", $"/schedules/{s.Id}", s);
        var d = new ScheduleFormDialogViewModel(Manager(), s, Today, Today);

        await d.LoadOptionsAsync();

        Assert.Equal("変更を保存", d.SubmitLabel);
        Assert.Equal("AC-01 エアコンプレッサー1号（稼働中ではありません）", d.Equipment!.Label);
        Assert.Equal(_airTpl.Id, d.Template!.AsGuid);
        Assert.Equal(_inspector.Id, d.Inspector!.AsGuid);
        await d.SubmitCommand.ExecuteAsync();
        Assert.Single(Server.To("PUT", $"/schedules/{s.Id}"));
    }

    [Fact]
    public async Task Rows_AreEditableOnlyBeforeStart_AndNotInThePast()
    {
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page(
            T.Schedule(InspectionStatus.NotStarted, date: Today),
            T.Schedule(InspectionStatus.InProgress, Guid.NewGuid(), 2, date: Today),
            T.Schedule(InspectionStatus.NotStarted, date: Today.AddDays(-1)),
            T.Schedule(InspectionStatus.NotStarted, date: Today, cancelled: true)));
        var vm = new SchedulesViewModel(Manager());

        await vm.OnNavigatedToAsync();

        Assert.Equal(new[] { true, false, false, false }, vm.Rows.Select(r => r.IsEditable).ToArray());
        Assert.Equal(0.6, vm.Rows[3].RowOpacity);
        Assert.Equal("4件", vm.CountText);
    }

    [Fact]
    public async Task IncludeCancelled_ReloadsWithFlag()
    {
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page<Schedule>());
        var vm = new SchedulesViewModel(Manager());
        await vm.OnNavigatedToAsync();

        vm.IncludeCancelled = true;
        await Eventually(() => Server.To("GET", "/schedules").Last().Q("includeCancelled") == "true");
    }

    [Fact]
    public async Task Cancel_PostsReason_AndShowsNotice()
    {
        var s = T.Schedule(date: Today);
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page(s));
        Server.On("POST", $"/schedules/{s.Id}/cancel", s with { IsCancelled = true });
        var vm = new SchedulesViewModel(Manager());
        await vm.OnNavigatedToAsync();
        Dialogs.Submit<CancelScheduleDialogViewModel>(d => d.Reason = "設備更新のため");

        await vm.Rows[0].CancelCommand.ExecuteAsync();

        AssertJson("""{"reason":"設備更新のため"}""", Server.Single("POST", $"/schedules/{s.Id}/cancel").Body);
        Assert.Equal("12月15日（火）の AC-01 の予定を取り消しました。", vm.Notice!.Text);
    }

    [Fact]
    public async Task Add_FromPage_ShowsSavedDay()
    {
        Options();
        var saved = T.Schedule(date: new DateOnly(2027, 1, 5));
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page<Schedule>());
        Server.On("POST", "/schedules", saved);
        var vm = new SchedulesViewModel(Manager());
        await vm.OnNavigatedToAsync();
        Dialogs.SubmitAfter<ScheduleFormDialogViewModel>(async d =>
        {
            await Eventually(() => d.EquipmentOptions.Count > 1);
            d.Date = new DateTime(2027, 1, 5);
            d.Equipment = Option.Find(d.EquipmentOptions, _air.Id.ToString());
            d.Inspector = Option.Find(d.InspectorOptions, _inspector.Id.ToString());
        });

        await vm.AddCommand.ExecuteAsync();

        Assert.Equal("1月5日（火）の AC-01 の予定を追加しました。", vm.Notice!.Text);
        Assert.Equal("2027年1月", vm.Calendar.Title); // 保存した日の月へ移る
        Assert.Equal("2027-01-05", Server.To("GET", "/schedules").Last().Q("from"));
    }
}

public class MasterTests : VmTest
{
    [Fact]
    public async Task Sites_ToggleActive_AndInvalidateOptions()
    {
        var site = T.Site("F1", active: true);
        Server.On("GET", "/factory-sites", T.Page(site));
        Server.On("PATCH", $"/factory-sites/{site.Id}/active", site with { IsActive = false });
        var session = Manager();
        var vm = new SitesTabViewModel(session);
        await vm.ActivateAsync();
        await session.SiteOptionsAsync(); // 選択肢をキャッシュしておく

        await vm.Rows[0].ToggleCommand.ExecuteAsync();

        AssertJson("""{"isActive":false}""", Server.Single("PATCH", $"/factory-sites/{site.Id}/active").Body);
        Assert.Equal("工場F1を無効にしました。", vm.Notice!.Text);
        await session.SiteOptionsAsync();
        Assert.Equal(4, Server.To("GET", "/factory-sites").Count()); // 一覧2回＋選択肢2回（取り直す）
    }

    [Fact]
    public async Task Sites_SearchIsDebounced()
    {
        Server.On("GET", "/factory-sites", T.Page<FactorySite>());
        var vm = new SitesTabViewModel(Manager());
        await vm.ActivateAsync();

        vm.Query = "第";
        vm.Query = "第1";
        Assert.Single(Server.To("GET", "/factory-sites")); // 打鍵ごとには検索しない
        ManualTimer.FireAll();

        await Eventually(() => Server.To("GET", "/factory-sites").Count() == 2);
        Assert.Equal("第1", Server.To("GET", "/factory-sites").Last().Q("q"));
        Assert.Equal("true", Server.To("GET", "/factory-sites").Last().Q("includeInactive"));
    }

    [Fact]
    public async Task SiteDialog_CreateAndUpdate()
    {
        Server.On("POST", "/factory-sites", T.Site("F9"));
        var create = new SiteDialogViewModel(Manager().Api, null) { Code = "f9", Name = "第9工場", Description = " " };
        await create.SubmitCommand.ExecuteAsync();
        AssertJson("""{"code":"f9","name":"第9工場","description":null}""", Server.Single("POST", "/factory-sites").Body);

        var existing = T.Site("F1");
        Server.On("PUT", $"/factory-sites/{existing.Id}", existing);
        var edit = new SiteDialogViewModel(Manager().Api, existing) { Name = "本社工場" };
        Assert.True(edit.IsCodeReadOnly);
        await edit.SubmitCommand.ExecuteAsync();
        AssertJson("""{"name":"本社工場","description":null}""", Server.Single("PUT", $"/factory-sites/{existing.Id}").Body);
    }

    [Fact]
    public async Task SiteDialog_DuplicateCode_ShowsFieldError()
    {
        Server.Fail("POST", "/factory-sites", 409, "duplicate_code", "同じコードの工場があります。", new Dictionary<string, string[]> { ["Code"] = ["使われています。"] });
        var d = new SiteDialogViewModel(Manager().Api, null) { Code = "F1", Name = "x" };

        await d.SubmitCommand.ExecuteAsync();

        Assert.Equal("使われています。", d.CodeError);
        Assert.Null(d.NameError);
    }

    [Fact]
    public async Task LocationDialog_RequiresSite_AndDefaultsToFilter()
    {
        var site = T.Site("F1");
        Server.On("GET", "/factory-sites", T.Page(site));
        Server.On("POST", "/locations", new Location(Guid.NewGuid(), site.Id, "F1", "工場F1", "L1", "機械室", null, null, true, T.Now, null));
        var none = new LocationDialogViewModel(Manager(), null, null);
        await none.LoadOptionsAsync();
        await none.SubmitCommand.ExecuteAsync();
        Assert.Equal("工場を選んでください。", none.ErrorMessage);

        var d = new LocationDialogViewModel(Manager(), null, site.Id) { Code = "L1", Name = "機械室", Floor = "1F" };
        await d.LoadOptionsAsync();
        Assert.Equal(site.Id, d.Site!.AsGuid);
        Assert.Equal("false", Server.To("GET", "/factory-sites").Last().Q("includeInactive")); // 追加先は有効な工場だけ
        await d.SubmitCommand.ExecuteAsync();
        Assert.Contains("\"floor\":\"1F\"", Server.Single("POST", "/locations").Body);
    }

    [Fact]
    public async Task Equipments_FiltersAreSent()
    {
        Server.On("GET", "/factory-sites", T.Page<FactorySite>());
        Server.On("GET", "/equipments", T.Page(T.Equipment(status: EquipmentStatus.UnderMaintenance)));
        var vm = new EquipmentsTabViewModel(Manager());
        await vm.ActivateAsync();
        Assert.Equal(ChipTone.Caution, vm.Rows[0].StatusTone);
        Assert.Equal("整備中", vm.Rows[0].StatusText);

        vm.Type = vm.TypeOptions.Single(o => o.Key == "DustCollector");
        vm.Status = vm.StatusOptions.Single(o => o.Key == "Retired");
        await Eventually(() => Server.To("GET", "/equipments").Last().Q("status") == "Retired");

        var last = Server.To("GET", "/equipments").Last();
        Assert.Equal(("DustCollector", "location", "1"), (last.Q("equipmentType"), last.Q("sort"), last.Q("page")));
    }

    [Fact]
    public async Task EquipmentDialog_Update_SendsStatus_AndRetiredCannotChange()
    {
        var e = T.Equipment(status: EquipmentStatus.InService);
        Server.On("GET", "/locations", T.Page<Location>());
        Server.On("PUT", $"/equipments/{e.Id}", e);
        var d = new EquipmentDialogViewModel(Manager(), e);
        await d.LoadOptionsAsync();
        Assert.Equal("第1工場 機械室（無効）", d.Location!.Label); // 無効になった設置場所も表示できる
        d.Status = d.StatusOptions.Single(o => o.Key == "Suspended");

        await d.SubmitCommand.ExecuteAsync();

        Assert.Equal("Suspended", (string)JsonNode.Parse(Server.Single("PUT", $"/equipments/{e.Id}").Body!)!["status"]!);
        Assert.False(new EquipmentDialogViewModel(Manager(), e with { Status = EquipmentStatus.Retired }).CanChangeStatus);
    }

    [Fact]
    public async Task EquipmentDialog_Create_RequiresType()
    {
        var loc = new Location(Guid.NewGuid(), T.SiteId, "F1", "工場F1", "L1", "機械室", null, null, true, T.Now, null);
        Server.On("GET", "/locations", T.Page(loc));
        var d = new EquipmentDialogViewModel(Manager(), null) { Code = "AC-9", Name = "x" };
        await d.LoadOptionsAsync();
        d.Location = Option.Find(d.LocationOptions, loc.Id.ToString());

        await d.SubmitCommand.ExecuteAsync();

        Assert.Equal("設置場所と設備種別を選んでください。", d.ErrorMessage);
        Assert.Empty(Server.To("POST", "/equipments"));
    }
}

public class TemplateTests : VmTest
{
    private readonly Guid _id = Guid.NewGuid();

    private async Task<TemplateEditorViewModel> OpenAsync(TemplateDetail t)
    {
        Server.On("GET", $"/templates/{_id}", t);
        Server.On("GET", "/templates", T.Page(T.Template(id: _id, published: t.IsPublished, active: t.IsActive, version: 2), T.Template(version: 1)));
        var vm = new TemplateEditorViewModel(Manager(), _id);
        await vm.OnNavigatedToAsync();
        return vm;
    }

    [Fact]
    public async Task List_LatestOnlyByDefault_AndCreateOpensEditor()
    {
        Server.On("GET", "/templates", T.Page(T.Template(published: false, active: false)));
        var created = T.TemplateDetail(_id);
        Server.On("POST", "/templates", created);
        var vm = new TemplatesViewModel(Manager());
        await vm.OnNavigatedToAsync();
        Assert.Equal("true", Server.Single("GET", "/templates").Q("latestOnly"));
        Assert.Equal(("✎ 下書き", ChipTone.Caution), (vm.Rows[0].StateText, vm.Rows[0].StateTone));
        Dialogs.Submit<CreateTemplateDialogViewModel>(d =>
        {
            d.Code = "AIR-W";
            d.Name = "週次";
            d.Type = d.TypeOptions.Single(o => o.Key == "AirCompressor");
        });

        await vm.CreateCommand.ExecuteAsync();

        AssertJson("""{"templateCode":"AIR-W","name":"週次","equipmentType":"AirCompressor","items":[]}""", Server.Single("POST", "/templates").Body);
        Assert.IsType<TemplateEditorViewModel>(Navigator.Last);
    }

    [Fact]
    public async Task Draft_EditRows_TracksDirty_AndCannotPublishUntilSaved()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, items: [T.TemplateItem("外観")]));
        Assert.True(vm.IsDraft);
        Assert.False(vm.IsDirty);
        Assert.True(vm.PublishCommand.CanExecute(null));

        vm.AddRowCommand.Execute(null);
        Assert.True(vm.IsDirty);
        Assert.True(vm.HasUnsavedChanges);
        Assert.False(vm.PublishCommand.CanExecute(null)); // 未保存のままは公開できない
        Assert.Equal("先に下書きを保存してください。", vm.PublishHint);
        Assert.Equal("2件", vm.RowsCountText);

        vm.Rows[1].RemoveCommand.Execute(null);
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task Draft_MoveAndTypeChange()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, items: [T.TemplateItem("A"), T.TemplateItem("B", InputType.Numeric, 1, 1m, 2m)]));
        Assert.False(vm.Rows[0].UpCommand.CanExecute(null));
        Assert.True(vm.Rows[1].IsNumeric);

        vm.Rows[1].UpCommand.Execute(null);
        Assert.Equal(new[] { "B", "A" }, vm.Rows.Select(r => r.ItemName).ToArray());
        Assert.Equal("1", vm.Rows[0].NumberText);

        vm.Rows[0].InputType = vm.Rows[0].InputTypeOptions.Single(o => o.Key == "Text");
        Assert.False(vm.Rows[0].IsNumeric);
        Assert.Equal(("", "", ""), (vm.Rows[0].Min, vm.Rows[0].Max, vm.Rows[0].Unit)); // 隠れた値は消す
    }

    [Fact]
    public async Task Save_ValidatesRows_ThenPutsItemsInScreenOrder()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, items: [T.TemplateItem("外観")]));
        Server.On("PUT", $"/templates/{_id}", T.TemplateDetail(_id));
        vm.AddRowCommand.Execute(null);

        await vm.SaveCommand.ExecuteAsync();
        Assert.Equal("項目名を入力してください。", vm.Rows[1].Error);
        Assert.Empty(Server.To("PUT", $"/templates/{_id}"));

        vm.Rows[1].ItemName = "吐出圧力";
        vm.Rows[1].InputType = vm.Rows[1].InputTypeOptions.Single(o => o.Key == "Numeric");
        vm.Rows[1].Min = "0.8";
        vm.Rows[1].Max = "0.6";
        await vm.SaveCommand.ExecuteAsync();
        Assert.Equal("下限は上限以下にしてください。", vm.Rows[1].Error);

        vm.Rows[1].Min = "0.6";
        vm.Rows[1].Max = "0.8";
        vm.Rows[1].Unit = "MPa";
        vm.Rows[1].UpCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync();

        var items = JsonNode.Parse(Server.Single("PUT", $"/templates/{_id}").Body!)!["items"]!.AsArray();
        Assert.Equal(("吐出圧力", 0, 0.6m), ((string)items[0]!["itemName"]!, (int)items[0]!["displayOrder"]!, (decimal)items[0]!["minimumValue"]!));
        Assert.Equal(("外観", 1), ((string)items[1]!["itemName"]!, (int)items[1]!["displayOrder"]!));
        Assert.Equal("下書きを保存しました。", vm.Notice!.Text);
    }

    [Fact]
    public async Task Publish_SendsActivateChoice()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, items: [T.TemplateItem("外観")]));
        Server.On("POST", $"/templates/{_id}/publish", T.TemplateDetail(_id, published: true));
        Dialogs.Handler = d =>
        {
            var c = (ConfirmDialogViewModel)d;
            Assert.True(c.HasCheck && c.IsChecked); // 既定は「同時に使用中にする」
            c.IsChecked = false;
            c.Close(true);
            return Task.CompletedTask;
        };

        await vm.PublishCommand.ExecuteAsync();

        AssertJson("""{"activate":false}""", Server.Single("POST", $"/templates/{_id}/publish").Body);
        Assert.Equal("公開しました。", vm.Notice!.Text);
    }

    [Fact]
    public async Task Publish_NeedsAtLeastOneActiveItem()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, items: [T.TemplateItem("外観") with { IsActive = false }]));
        Assert.False(vm.PublishCommand.CanExecute(null));
        Assert.Equal("有効な項目が1つ以上必要です。", vm.PublishHint);
    }

    [Fact]
    public async Task DeleteDraft_NavigatesBackWithoutUnsavedPrompt()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, items: [T.TemplateItem("外観")]));
        Server.On("DELETE", $"/templates/{_id}", (object?)null);
        vm.AddRowCommand.Execute(null);

        await vm.DeleteCommand.ExecuteAsync();

        Assert.Single(Server.To("DELETE", $"/templates/{_id}"));
        Assert.IsType<TemplatesViewModel>(Navigator.Last);
        Assert.False(vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task Published_NextVersionAndDeactivate()
    {
        var vm = await OpenAsync(T.TemplateDetail(_id, published: true, active: true, items: [T.TemplateItem("圧力", InputType.Numeric, 0, null, 0.8m)]));
        Assert.True(vm.IsPublished);
        Assert.Equal("数値 0.8 MPa 以下・必須", vm.PublishedItems[0].Spec);
        Assert.Equal(2, vm.Versions.Count);
        Assert.True(vm.Versions[0].IsCurrent);
        Assert.False(vm.Versions[0].OpenCommand.CanExecute(null));
        Assert.Equal("AIR-W", Server.To("GET", "/templates").Last().Q("templateCode"));

        Server.On("PATCH", $"/templates/{_id}/active", T.TemplateDetail(_id, published: true, active: false));
        await vm.DeactivateCommand.ExecuteAsync();
        Assert.True(Dialogs.Last<ConfirmDialogViewModel>().IsDanger);
        AssertJson("""{"isActive":false}""", Server.Single("PATCH", $"/templates/{_id}/active").Body);

        var next = Guid.NewGuid();
        Server.On("POST", $"/templates/{_id}/versions", T.TemplateDetail(next));
        await vm.NextVersionCommand.ExecuteAsync();
        Assert.IsType<TemplateEditorViewModel>(Navigator.Last);
    }
}

public class OperatorTests : VmTest
{
    [Fact]
    public async Task CannotDeactivateSelf()
    {
        Server.On("GET", "/operators", T.Page(T.Operator(Role.MaintenanceManager, id: T.MeId, login: "admin"), T.Operator()));
        var vm = new OperatorsViewModel(Manager());
        await vm.OnNavigatedToAsync();

        Assert.True(vm.Rows[0].IsSelf);
        Assert.False(vm.Rows[0].ToggleCommand.CanExecute(null));
        Assert.True(vm.Rows[1].ToggleCommand.CanExecute(null));
    }

    [Fact]
    public async Task Deactivate_ConfirmsAsDanger_AndPatches()
    {
        var op = T.Operator();
        Server.On("GET", "/operators", T.Page(op));
        Server.On("PATCH", $"/operators/{op.Id}/active", op with { IsActive = false });
        var vm = new OperatorsViewModel(Manager());
        await vm.OnNavigatedToAsync();

        await vm.Rows[0].ToggleCommand.ExecuteAsync();

        var c = Dialogs.Last<ConfirmDialogViewModel>();
        Assert.True(c.IsDanger);
        Assert.Equal("点検 二郎を無効にしますか？", c.Title);
        AssertJson("""{"isActive":false}""", Server.Single("PATCH", $"/operators/{op.Id}/active").Body);
        Assert.StartsWith("点検 二郎を無効にしました。", vm.Notice!.Text);
    }

    [Fact]
    public async Task LastManagerError_IsShown()
    {
        var op = T.Operator(Role.MaintenanceManager);
        Server.On("GET", "/operators", T.Page(op));
        Server.Fail("PATCH", $"/operators/{op.Id}/active", 409, "last_manager", "有効な保全管理者が0人になるため変更できません。");
        var vm = new OperatorsViewModel(Manager());
        await vm.OnNavigatedToAsync();

        await vm.Rows[0].ToggleCommand.ExecuteAsync();

        Assert.Equal("有効な保全管理者が0人になるため変更できません。", vm.Notice!.Text);
        Assert.Equal(NoticeKind.Error, vm.Notice.Kind);
    }

    [Fact]
    public async Task Create_SendsSelectedRole()
    {
        Server.On("GET", "/operators", T.Page<Operator>());
        Server.On("POST", "/operators", T.Operator(Role.MaintenanceManager, login: "mgr2"));
        var vm = new OperatorsViewModel(Manager());
        await vm.OnNavigatedToAsync();
        Dialogs.Submit<OperatorCreateDialogViewModel>(d =>
        {
            Assert.True(d.IsInspector); // 既定は点検担当者
            d.LoginId = "mgr2";
            d.DisplayName = "保全 二郎";
            d.Password = "password1234";
            d.IsManager = true;
        });

        await vm.CreateCommand.ExecuteAsync();

        AssertJson("""{"loginId":"mgr2","displayName":"保全 二郎","role":"MaintenanceManager","password":"password1234"}""", Server.Single("POST", "/operators").Body);
        Assert.Equal("点検 二郎（mgr2）を追加しました。", vm.Notice!.Text);
    }

    [Fact]
    public async Task ResetPassword_MapsServerFieldError()
    {
        var op = T.Operator();
        Server.Fail("POST", $"/operators/{op.Id}/password", 422, "validation_failed", "入力内容を確認してください。", new Dictionary<string, string[]> { ["NewPassword"] = ["数字を含めてください。"] });
        var d = new OperatorPasswordDialogViewModel(Manager().Api, op) { Password = "abcdefghij" };

        await d.SubmitCommand.ExecuteAsync();

        Assert.Equal("数字を含めてください。", d.NewPasswordError);
        Assert.Equal("点検 二郎 のパスワード再設定", d.Title);
    }

    [Fact]
    public async Task RoleFilter_And_Search()
    {
        Server.On("GET", "/operators", T.Page<Operator>());
        var vm = new OperatorsViewModel(Manager());
        await vm.OnNavigatedToAsync();

        vm.Role = vm.RoleOptions.Single(o => o.Key == "MaintenanceManager");
        await Eventually(() => Server.To("GET", "/operators").Count() == 2);
        vm.Query = "保全";
        ManualTimer.FireAll();
        await Eventually(() => Server.To("GET", "/operators").Count() == 3);

        var last = Server.To("GET", "/operators").Last();
        Assert.Equal(("MaintenanceManager", "保全", "true"), (last.Q("role"), last.Q("q"), last.Q("includeInactive")));
    }
}

public class AuditLogTests : VmTest
{
    [Fact]
    public async Task DefaultsToLastSevenDays_AndFilters()
    {
        Server.On("GET", "/operators", T.Page(T.Operator()));
        Server.On("GET", "/audit-logs", T.Page<AuditLog>());
        var vm = new AuditLogsViewModel(Manager());
        await vm.OnNavigatedToAsync();

        var first = Server.To("GET", "/audit-logs").First();
        Assert.Equal(("2026-12-09", "2026-12-15", "10"), (first.Q("from"), first.Q("to"), first.Q("pageSize")));
        Assert.Equal(2, vm.OperatorOptions.Count);

        vm.Result = vm.ResultOptions.Single(o => o.Key == "false");
        vm.Action = vm.ActionOptions.Single(o => o.Key == "LoginFailed");
        await Eventually(() => Server.To("GET", "/audit-logs").Last().Q("actionType") == "LoginFailed");
        Assert.Equal("false", Server.To("GET", "/audit-logs").Last().Q("succeeded"));
    }

    [Fact]
    public void Row_FormatsJapaneseJson_AndFailure()
    {
        var before = JsonSerializer.Deserialize<JsonElement>("""{"name":"第1工場","isActive":true}""");
        var row = new AuditLogRow(new AuditLog(Guid.NewGuid(), T.Now, null, null, AuditActionType.LoginFailed, AuditEntityType.Operator, null, before, null, "locked_out", false, "c-1"));

        Assert.Contains("\"第1工場\"", row.Before); // 日本語をエスケープしない
        Assert.Contains("\n", row.Before);
        Assert.Equal("—", row.After);
        Assert.Equal("（操作者不明）", row.Operator);
        Assert.Equal(("✕ 失敗", ChipTone.Danger), (row.ResultText, row.ResultTone));
        Assert.Equal("対象ID —・相関ID c-1", row.Ids);
        Assert.True(row.HasDetail);
    }
}
