using System.Text.Json.Nodes;
using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.Tests;

public class MonthCalendarTests : VmTest
{
    [Fact]
    public async Task BuildsMonth_WithLeadingBlanks_AndCounts()
    {
        Server.On("GET", "/schedules/calendar", new[]
        {
            new ScheduleCalendarDay(new DateOnly(2026, 12, 15), 4, 1, 1, 1, 1, 0), // 未着手・実施中・差戻しで残3
            new ScheduleCalendarDay(new DateOnly(2026, 12, 16), 2, 0, 0, 1, 0, 1), // 全部済み
        });
        var cal = new MonthCalendarViewModel(Inspector().Api, Today, Today);

        await cal.ReloadAsync();

        Assert.Equal("2026年12月", cal.Title);
        Assert.Equal(2, cal.Cells.TakeWhile(c => c.IsBlank).Count()); // 2026/12/1 は火曜
        Assert.Equal(2 + 31, cal.Cells.Count);
        var day15 = cal.Cells.Single(c => c.Date == Today);
        Assert.True(day15.IsToday && day15.IsSelected && day15.HasOpen);
        Assert.Equal("残3", day15.SubText);
        Assert.Equal("2件", cal.Cells.Single(c => c.Date == Today.AddDays(1)).SubText);
        Assert.Equal(string.Empty, cal.Cells.Single(c => c.Date == Today.AddDays(2)).SubText);
        var req = Server.Single("GET", "/schedules/calendar");
        Assert.Equal(("2026-12-01", "2026-12-31"), (req.Q("from"), req.Q("to")));
    }

    [Fact]
    public async Task Next_LoadsNextMonth_AndToday_Returns()
    {
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        var cal = new MonthCalendarViewModel(Inspector().Api, Today, Today);

        await cal.NextCommand.ExecuteAsync();
        Assert.Equal("2027年1月", cal.Title);
        Assert.Equal("2027-01-31", Server.To("GET", "/schedules/calendar").Last().Q("to"));
        Assert.Equal(5, cal.Cells.TakeWhile(c => c.IsBlank).Count()); // 2027/1/1 は金曜

        await cal.TodayCommand.ExecuteAsync();
        Assert.Equal("2026年12月", cal.Title);
    }

    [Fact]
    public void Select_RaisesEvent_AndMovesHighlight()
    {
        var cal = new MonthCalendarViewModel(Inspector().Api, Today, Today);
        DateOnly? picked = null;
        cal.SelectedDateChanged += d => picked = d;

        cal.Cells.Single(c => c.Date == new DateOnly(2026, 12, 3)).SelectCommand.Execute(null);

        Assert.Equal(new DateOnly(2026, 12, 3), picked);
        Assert.Single(cal.Cells.Where(c => c.IsSelected));
        Assert.Equal("12月3日（木）、予定なし", cal.Cells.Single(c => c.IsSelected).ToolTip);
    }
}

public class MemberHomeTests : VmTest
{
    [Fact]
    public async Task LoadsTodaysSchedules_ForSelectedDate()
    {
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page(T.Schedule(), T.Schedule(InspectionStatus.InProgress, Guid.NewGuid(), 2)));
        var vm = new MemberHomeViewModel(Inspector());

        await vm.OnNavigatedToAsync();

        Assert.Equal("今日の点検", vm.DayTitle);
        Assert.Equal("2件", vm.CountText);
        Assert.Equal(new[] { "点検を開始", "入力を再開" }, vm.Cards.Select(c => c.ActionLabel).ToArray());
        var req = Server.Single("GET", "/schedules");
        Assert.Equal(("2026-12-15", "2026-12-15", "equipment"), (req.Q("from"), req.Q("to"), req.Q("sort")));
    }

    [Fact]
    public async Task EmptyDay_ShowsEmptyState()
    {
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page<Schedule>());
        var vm = new MemberHomeViewModel(Inspector(), new DateOnly(2026, 12, 20));

        await vm.OnNavigatedToAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasCards);
        Assert.Equal("12月20日（日）の点検", vm.DayTitle);
    }

    [Fact]
    public async Task OpenInProgress_GoesStraightToEntry_WithoutStarting()
    {
        var id = Guid.NewGuid();
        Server.On("GET", "/schedules", T.Page(T.Schedule(InspectionStatus.InProgress, id, 2)));
        var vm = new MemberHomeViewModel(Inspector());
        await vm.ReloadDayAsync();

        await vm.Cards[0].OpenCommand.ExecuteAsync();

        Assert.IsType<InspectionEntryViewModel>(Navigator.Last);
        Assert.Empty(Dialogs.Shown);
        Assert.Empty(Server.Calls.Where(r => r.Path.EndsWith("/start", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task OpenNotStarted_Confirms_ThenStartsWithRevision()
    {
        var s = T.Schedule(InspectionStatus.NotStarted, Guid.NewGuid(), 1);
        var started = T.Detail(s.InspectionId!.Value, InspectionStatus.InProgress, 2);
        Server.On("GET", "/schedules", T.Page(s));
        Server.On("POST", $"/schedules/{s.Id}/start", started);
        var vm = new MemberHomeViewModel(Inspector());
        await vm.ReloadDayAsync();

        await vm.Cards[0].OpenCommand.ExecuteAsync();

        var confirm = Dialogs.Last<ConfirmDialogViewModel>();
        Assert.Equal("点検を開始しますか？", confirm.Title);
        Assert.Equal("AC-01 エアコンプレッサー1号", confirm.Subject);
        AssertJson("""{"expectedRevision":1}""", Server.Single("POST", $"/schedules/{s.Id}/start").Body);
        var entry = Assert.IsType<InspectionEntryViewModel>(Navigator.Last);
        Assert.Equal((started.Id, 2L), (entry.Detail!.Id, entry.Detail.Revision)); // 取り直さずに開始結果をそのまま使う
        Assert.Empty(Server.To("GET", $"/inspections/{started.Id}"));
    }

    [Fact]
    public async Task OpenNotStarted_Declined_DoesNothing()
    {
        var s = T.Schedule();
        Server.On("GET", "/schedules", T.Page(s));
        var vm = new MemberHomeViewModel(Inspector());
        await vm.ReloadDayAsync();
        Dialogs.Decline();

        await vm.Cards[0].OpenCommand.ExecuteAsync();

        Assert.Empty(Navigator.Pages);
        Assert.Empty(Server.To("POST", $"/schedules/{s.Id}/start"));
    }

    [Fact]
    public async Task OpenReturned_ResumesWithoutConfirm()
    {
        var s = T.Schedule(InspectionStatus.Returned, Guid.NewGuid(), 5);
        Server.On("GET", "/schedules", T.Page(s));
        Server.On("POST", $"/schedules/{s.Id}/start", T.Detail(s.InspectionId!.Value, InspectionStatus.InProgress, 6));
        var vm = new MemberHomeViewModel(Inspector());
        await vm.ReloadDayAsync();

        await vm.Cards[0].OpenCommand.ExecuteAsync();

        Assert.Empty(Dialogs.Shown);
        Assert.Equal("差戻しを修正", vm.Cards[0].ActionLabel);
        Assert.IsType<InspectionEntryViewModel>(Navigator.Last);
    }

    [Fact]
    public async Task StartFailure_ShowsMessageOnTheCard_AndReloads()
    {
        var s = T.Schedule(InspectionStatus.NotStarted, Guid.NewGuid(), 1);
        Server.On("GET", "/schedules", T.Page(s));
        Server.Fail("POST", $"/schedules/{s.Id}/start", 409, "stale_revision", "他の端末で開始されています。");
        var vm = new MemberHomeViewModel(Inspector());
        await vm.ReloadDayAsync();
        var card = vm.Cards[0];

        await card.OpenCommand.ExecuteAsync();

        Assert.Equal("他の端末で開始されています。", card.Message);
        Assert.False(card.IsStarting);
        Assert.Empty(Navigator.Pages);
        await Eventually(() => Server.To("GET", "/schedules").Count() == 2, "一覧を取り直す");
    }
}

public class MemberInspectionsTests : VmTest
{
    [Fact]
    public async Task Filters_AreSent_AndResetToFirstPage()
    {
        Server.On("GET", "/inspections", T.Page(2, 5, 12, T.Item(Guid.NewGuid())));
        var vm = new MemberInspectionsViewModel(Inspector());
        await vm.OnNavigatedToAsync();
        Assert.Equal(2, vm.Pager.Page);

        vm.Status = vm.StatusOptions.Single(o => o.Key == "Returned");
        vm.From = new DateTime(2026, 12, 1);
        await Eventually(() => Server.To("GET", "/inspections").Last().Q("from") == "2026-12-01");

        var last = Server.To("GET", "/inspections").Last();
        Assert.Equal(("Returned", "1", "5", "dateDesc"), (last.Q("status"), last.Q("page"), last.Q("pageSize"), last.Q("sort")));
    }

    [Fact]
    public async Task Row_WithoutInspection_OpensTheScheduleDay()
    {
        Server.On("GET", "/inspections", T.Page(T.Item(null, InspectionStatus.NotStarted), T.Item(Guid.NewGuid(), InspectionStatus.Completed, abnormal: 2)));
        var vm = new MemberInspectionsViewModel(Inspector());
        await vm.ReloadAsync();

        await vm.Rows[0].OpenCommand.ExecuteAsync();
        var home = Assert.IsType<MemberHomeViewModel>(Navigator.Last);
        Assert.Equal(new DateOnly(2026, 12, 14), home.SelectedDate);

        Assert.Equal("▲ 異常 2", vm.Rows[1].AbnormalText);
        Assert.StartsWith("機械室・週次点検・完了", vm.Rows[1].Sub1);
        await vm.Rows[1].OpenCommand.ExecuteAsync();
        Assert.IsType<InspectionEntryViewModel>(Navigator.Last);
    }

    [Fact]
    public async Task Empty_And_Error_States()
    {
        Server.On("GET", "/inspections", T.Page<InspectionListItem>());
        var vm = new MemberInspectionsViewModel(Inspector());
        await vm.ReloadAsync();
        Assert.True(vm.IsEmpty);

        Server.Fail("GET", "/inspections", 500, "internal_error");
        await vm.ReloadAsync();
        Assert.False(vm.IsEmpty); // エラーのときは「空」と言わない
        Assert.True(vm.Load.HasError);
    }
}

/// <summary>点検入力（MEM-103）：保存・完了・競合・開始の取消・写真。</summary>
public class InspectionEntryTests : VmTest
{
    private readonly Guid _id = Guid.NewGuid();
    private InspectionDetail _current = null!;

    private async Task<InspectionEntryViewModel> OpenAsync(InspectionDetail detail)
    {
        _current = detail;
        Server.On("GET", $"/inspections/{_id}", _ => FakeServer.Json(_current));
        var vm = new InspectionEntryViewModel(Inspector(), _id);
        await vm.OnNavigatedToAsync();
        return vm;
    }

    private Task<InspectionEntryViewModel> OpenTypicalAsync(long revision = 3)
        => OpenAsync(T.Detail(_id, InspectionStatus.InProgress, revision,
            T.Result(InputType.NormalAbnormal, "外観"),
            T.Result(InputType.Numeric, "吐出圧力", min: 0.6m, max: 0.8m),
            T.Result(InputType.Text, "備考", required: false)));

    [Fact]
    public async Task Load_ShowsEditableItems()
    {
        var vm = await OpenTypicalAsync();

        Assert.True(vm.IsEditable);
        Assert.Equal(3, vm.Results.Count);
        Assert.Equal("AC-01", vm.EquipmentCode);
        Assert.False(vm.IsDirty);
        Assert.Equal("変更はありません", vm.SaveStateText);
        Assert.Equal("必須の未入力 2件", vm.MissingText);
        Assert.False(vm.SaveDraftCommand.CanExecute(null)); // 変更がなければ保存できない
    }

    [Fact]
    public async Task Choice_TogglesAndMarksDirty()
    {
        var vm = await OpenTypicalAsync();
        var r = vm.Results[0];

        r.ChooseNoCommand.Execute(null);
        Assert.True(r.IsNo);
        Assert.True(r.IsAbnormal);
        Assert.Equal("異常 ✕", r.NoLabel);
        Assert.True(vm.IsDirty);
        Assert.True(vm.HasUnsavedChanges);
        Assert.Equal("未保存の変更があります", vm.SaveStateText);
        Assert.True(vm.SaveDraftCommand.CanExecute(null));

        r.ChooseNoCommand.Execute(null); // もう一度押すと未選択
        Assert.False(r.IsNo);
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task Numeric_PreviewJudgesAgainstRange()
    {
        var vm = await OpenTypicalAsync();
        var r = vm.Results[1];

        r.NumericText = "０．９";
        Assert.True(r.IsAbnormal);
        Assert.Equal(0.9, r.GaugeValue);
        Assert.Equal("0.6～0.8 MPa", r.RangeText);

        r.NumericText = "0.8";
        Assert.False(r.IsAbnormal); // 境界値は正常

        r.NumericText = "abc";
        Assert.True(r.IsNumericInvalid);
        Assert.Null(r.GaugeValue);
    }

    [Fact]
    public async Task SaveDraft_SendsAllItemsWithRevision_AndReloads()
    {
        var vm = await OpenTypicalAsync(revision: 3);
        Server.On("PUT", $"/inspections/{_id}/draft", _ =>
        {
            _current = _current with { Revision = 4 };
            return FakeServer.Json(T.State(_id, InspectionStatus.InProgress, 4));
        });
        vm.Results[0].ChooseYesCommand.Execute(null);
        vm.Results[1].NumericText = "0.72";
        vm.Results[2].TextValue = "  特になし  ";
        vm.Results[2].ShowComment = true;
        vm.Results[2].CommentText = "c";

        await vm.SaveDraftCommand.ExecuteAsync();

        var body = JsonNode.Parse(Server.Single("PUT", $"/inspections/{_id}/draft").Body!)!;
        Assert.Equal(3, (long)body["expectedRevision"]!);
        var items = body["items"]!.AsArray();
        Assert.Equal(3, items.Count);
        Assert.True((bool)items[0]!["checkValue"]!);
        Assert.Equal(0.72m, (decimal)items[1]!["numericValue"]!);
        Assert.Null(items[1]!["checkValue"]); // 種別に合わない値は送らない
        Assert.Equal("特になし", (string)items[2]!["textValue"]!);
        Assert.Equal("c", (string)items[2]!["comment"]!);
        Assert.Equal("下書きを保存しました。", vm.Notice!.Text);
        Assert.Equal(4, vm.Detail!.Revision);
        Assert.Equal(2, Server.To("GET", $"/inspections/{_id}").Count());
    }

    [Fact]
    public async Task SaveDraft_InvalidNumber_StopsBeforeSending()
    {
        var vm = await OpenTypicalAsync();
        vm.Results[1].NumericText = "1..2";

        await vm.SaveDraftCommand.ExecuteAsync();

        Assert.Empty(Server.To("PUT", $"/inspections/{_id}/draft"));
        Assert.Equal("数値で入力してください（例：0.72）。", vm.Results[1].InvalidMessage);
        Assert.Equal(NoticeKind.Error, vm.Notice!.Kind);
        Assert.True(vm.IsDirty); // 入力は消さない
    }

    [Fact]
    public async Task Stale_OnSave_ShowsReloadAction_ThatDiscardsInput()
    {
        var vm = await OpenTypicalAsync();
        Server.Fail("PUT", $"/inspections/{_id}/draft", 409, "stale_revision");
        vm.Results[0].ChooseYesCommand.Execute(null);

        await vm.SaveDraftCommand.ExecuteAsync();

        Assert.Equal(NoticeKind.Stale, vm.Notice!.Kind);
        Assert.Equal("最新の内容を読み込む", vm.Notice.ActionLabel);
        Assert.True(vm.IsDirty); // 自動では上書きしない

        _current = _current with { Revision = 9 };
        await ((AsyncCommand)vm.Notice.Action!).ExecuteAsync();

        Assert.Null(vm.Notice);
        Assert.False(vm.IsDirty);
        Assert.Equal(9, vm.Detail!.Revision);
    }

    [Fact]
    public async Task Complete_WithUnsavedChanges_SavesFirst_ThenCompletesWithNewRevision()
    {
        var vm = await OpenTypicalAsync(revision: 3);
        Server.On("PUT", $"/inspections/{_id}/draft", _ =>
        {
            _current = _current with { Revision = 4 };
            return FakeServer.Json(T.State(_id, InspectionStatus.InProgress, 4));
        });
        Server.On("POST", $"/inspections/{_id}/complete", _ =>
        {
            _current = _current with { Revision = 5, Status = InspectionStatus.Completed };
            return FakeServer.Json(T.State(_id, InspectionStatus.Completed, 5));
        });
        vm.Results[0].ChooseYesCommand.Execute(null);
        vm.Results[1].NumericText = "0.7";

        await vm.CompleteCommand.ExecuteAsync();

        var confirm = Dialogs.Last<ConfirmDialogViewModel>();
        Assert.Equal("未保存の変更は、完了の前に保存します。", confirm.Note);
        Assert.Null(confirm.Warning);
        var calls = Server.Calls.Where(r => r.Method != "GET").Select(r => r.Path.Split('/').Last()).ToArray();
        Assert.Equal(new[] { "draft", "complete" }, calls);
        AssertJson("""{"expectedRevision":4}""", Server.Single("POST", $"/inspections/{_id}/complete").Body);
        Assert.False(vm.IsEditable);
        Assert.Equal("点検を完了しました。管理者の承認を待っています。", vm.Notice!.Text);
    }

    [Fact]
    public async Task Complete_WithoutChanges_UsesCurrentRevision_AndWarnsMissingRequired()
    {
        var vm = await OpenTypicalAsync(revision: 7);
        Server.On("POST", $"/inspections/{_id}/complete", T.State(_id, InspectionStatus.Completed, 8));

        await vm.CompleteCommand.ExecuteAsync();

        Assert.Equal("必須の未入力があります：外観、吐出圧力", Dialogs.Last<ConfirmDialogViewModel>().Warning);
        Assert.Empty(Server.To("PUT", $"/inspections/{_id}/draft"));
        AssertJson("""{"expectedRevision":7}""", Server.Single("POST", $"/inspections/{_id}/complete").Body);
    }

    [Fact]
    public async Task Complete_Declined_SendsNothing()
    {
        var vm = await OpenTypicalAsync();
        Dialogs.Decline();

        await vm.CompleteCommand.ExecuteAsync();

        Assert.Empty(Server.Calls.Where(r => r.Method != "GET"));
    }

    [Fact]
    public async Task Complete_ServerRejectsMissingItems_ShowsServerMessage()
    {
        var vm = await OpenTypicalAsync();
        Server.Fail("POST", $"/inspections/{_id}/complete", 422, "validation_failed", "必須項目が未入力です：外観");

        await vm.CompleteCommand.ExecuteAsync();

        Assert.Equal("必須項目が未入力です：外観", vm.Notice!.Text);
        Assert.True(vm.IsEditable);
    }

    [Fact]
    public async Task CancelStart_OnlyWhenNothingEntered()
    {
        var vm = await OpenTypicalAsync();
        Assert.True(vm.CanCancelStart);

        vm.Results[0].ChooseYesCommand.Execute(null);
        Assert.False(vm.CanCancelStart); // 入力したら取り消せない

        var withPhoto = await OpenAsync(T.Detail(_id, InspectionStatus.InProgress, 3, T.Result(photos: [T.Photo()])));
        Assert.False(withPhoto.CanCancelStart);
    }

    [Fact]
    public async Task CancelStart_CallsApi_AndReturnsHomeWithoutUnsavedPrompt()
    {
        var vm = await OpenTypicalAsync(revision: 2);
        Server.On("POST", $"/inspections/{_id}/cancel-start", T.State(_id, InspectionStatus.NotStarted, 3));

        await vm.CancelStartCommand.ExecuteAsync();

        Assert.Equal("開始を取り消しますか？", Dialogs.Last<ConfirmDialogViewModel>().Title);
        AssertJson("""{"expectedRevision":2}""", Server.Single("POST", $"/inspections/{_id}/cancel-start").Body);
        Assert.IsType<MemberHomeViewModel>(Navigator.Last);
        Assert.False(vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task NotStarted_StartFromEntry_ConfirmsAndApplies()
    {
        var detail = T.Detail(_id, InspectionStatus.NotStarted, 1);
        var vm = await OpenAsync(detail);
        Assert.True(vm.ShowStartPanel);
        Assert.Equal("点検を開始", vm.StartButtonText);
        Server.On("POST", $"/schedules/{detail.ScheduleId}/start", T.Detail(_id, InspectionStatus.InProgress, 2, T.Result()));

        await vm.StartCommand.ExecuteAsync();

        Assert.Single(Dialogs.Shown.OfType<ConfirmDialogViewModel>());
        Assert.True(vm.IsEditable);
        Assert.Single(vm.Results);
        Assert.False(vm.ShowStartPanel);
    }

    [Fact]
    public async Task Returned_ShowsReason_AndResumesWithoutConfirm()
    {
        var detail = T.Detail(_id, InspectionStatus.Returned, 6, T.Result(check: true));
        var vm = await OpenAsync(detail);
        Assert.True(vm.ShowReturnReason);
        Assert.Equal("再測定してください", vm.ReturnReason);
        Assert.Equal("再開して修正", vm.StartButtonText);
        Assert.False(vm.Results[0].ChooseYesCommand.CanExecute(null)); // 再開するまでは入力できない
        Server.On("POST", $"/schedules/{detail.ScheduleId}/start", detail with { Status = InspectionStatus.InProgress, Revision = 7 });

        await vm.StartCommand.ExecuteAsync();

        Assert.Empty(Dialogs.Shown);
        Assert.True(vm.Results[0].ChooseYesCommand.CanExecute(null));
    }

    [Fact]
    public async Task Completed_IsReadOnly()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Completed, 5, T.Result(check: true)));

        Assert.False(vm.IsEditable);
        Assert.False(vm.CompleteCommand.CanExecute(null));
        Assert.True(vm.Results[0].IsReadOnly);
        Assert.False(vm.Results[0].AddPhotoCommand.CanExecute(null));
        Assert.Empty(vm.MissingRequired);
    }

    [Fact]
    public async Task AddPhoto_UploadsWithRevision_AndKeepsUnsavedInputOfOtherItems()
    {
        var vm = await OpenTypicalAsync(revision: 3);
        var photoTarget = vm.Results[0];
        vm.Results[1].NumericText = "0.75"; // 未保存の入力
        Files.Next = new PickedFile("現場.jpg", [1, 2, 3]);
        Server.On("POST", $"/inspections/{_id}/results/{photoTarget.Result.Id}/photos", _ =>
        {
            var photo = T.Photo();
            _current = _current with
            {
                Revision = 4,
                Results = [_current.Results[0] with { Photos = [photo] }, _current.Results[1], _current.Results[2]],
            };
            return FakeServer.Json(new PhotoUploaded(photo.Id, _id, photoTarget.Result.Id, 4, PhotoStorageState.Ready, "image/jpeg", 3, 1, 1, photo.ContentUrl));
        });

        await photoTarget.AddPhotoCommand.ExecuteAsync();

        var post = Server.Single("POST", $"/inspections/{_id}/results/{photoTarget.Result.Id}/photos");
        Assert.Contains("name=expectedRevision", post.Body);
        Assert.Contains("\r\n\r\n3\r\n", post.Body);
        Assert.Single(photoTarget.Photos);
        Assert.Equal("1枚", photoTarget.PhotoCountText);
        Assert.Equal("0.75", vm.Results[1].NumericText); // 写真の後で読み直しても入力は消えない
        Assert.True(vm.IsDirty);
        Assert.Equal(4, vm.Rev());
    }

    [Fact]
    public async Task AddPhoto_TooLargeOrWrongType_IsRejectedLocally()
    {
        var vm = await OpenTypicalAsync();
        var r = vm.Results[0];

        Files.Throw = new FileTooLargeException(20_000_000, 10_485_760);
        await r.AddPhotoCommand.ExecuteAsync();
        Assert.StartsWith("写真のサイズが大きすぎます（19.1 MB）", r.PhotoMessage);

        Files.Throw = null;
        Files.Next = new PickedFile("図面.pdf", [1]);
        await r.AddPhotoCommand.ExecuteAsync();
        Assert.Equal("JPEG・PNG・WebP の写真を選んでください。", r.PhotoMessage);

        Assert.Empty(Server.Calls.Where(c => c.Method == "POST"));
    }

    [Fact]
    public async Task AddPhoto_Cancelled_DoesNothing()
    {
        var vm = await OpenTypicalAsync();
        Files.Next = null;

        await vm.Results[0].AddPhotoCommand.ExecuteAsync();

        Assert.Null(vm.Results[0].PhotoMessage);
        Assert.Empty(Server.Calls.Where(c => c.Method == "POST"));
    }

    [Fact]
    public async Task DeletePhoto_ConfirmsAndSendsRevision()
    {
        var photo = T.Photo();
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.InProgress, 6, T.Result(photos: [photo])));
        Server.On("DELETE", $"/photos/{photo.Id}", new PhotoDeleted(photo.Id, _id, 7));
        var thumb = vm.Results[0].Photos.Single();
        Assert.True(thumb.CanDelete);

        await thumb.DeleteCommand.ExecuteAsync();

        Assert.True(Dialogs.Last<ConfirmDialogViewModel>().IsDanger);
        Assert.Equal("expectedRevision=6", Server.Single("DELETE", $"/photos/{photo.Id}").Query);
    }

    [Fact]
    public async Task PhotoOfReadOnlyInspection_CannotBeDeleted()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.Approved, 6, T.Result(photos: [T.Photo()])));
        Assert.False(vm.Results[0].Photos.Single().CanDelete);
        Assert.True(vm.Results[0].ShowPhotoPanel);
    }

    [Fact]
    public async Task Comment_IsShownWhenItHasText()
    {
        var vm = await OpenAsync(T.Detail(_id, InspectionStatus.InProgress, 1, T.Result(comment: "前回より音が大きい"), T.Result()));
        Assert.True(vm.Results[0].ShowComment);
        Assert.False(vm.Results[0].ShowCommentButton);
        Assert.False(vm.Results[1].ShowComment);
        Assert.True(vm.Results[1].ShowCommentButton);
        vm.Results[1].ShowCommentCommand.Execute(null);
        Assert.True(vm.Results[1].ShowComment);
    }
}

internal static class EntryExtensions
{
    public static long Rev(this InspectionEntryViewModel vm) => vm.Detail!.Revision;
}
