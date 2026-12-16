using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.Tests;

public class LoadStateTests : VmTest
{
    [Fact]
    public async Task Success_MarksLoaded_AndRaisesCompleted()
    {
        var completed = 0;
        var state = new LoadState(() => Task.CompletedTask);
        state.Completed += () => completed++;
        Assert.False(state.HasLoaded);

        var ok = await state.RunAsync(_ => Task.CompletedTask);

        Assert.True(ok);
        Assert.True(state.HasLoaded);
        Assert.False(state.IsLoading);
        Assert.Equal(1, completed);
    }

    [Fact]
    public async Task Error_ShowsUserMessage_AndKeepsHasLoadedFalse()
    {
        var state = new LoadState(() => Task.CompletedTask);

        var ok = await state.RunAsync(_ => throw new ApiError(503, ErrorCodes.InternalError));

        Assert.False(ok);
        Assert.True(state.HasError);
        Assert.Equal("サーバーでエラーが発生しました。時間をおいて再試行してください。", state.Error);
        Assert.False(state.HasLoaded);
    }

    [Fact]
    public async Task NewerLoad_WinsOverOlderSlowResponse()
    {
        var state = new LoadState(() => Task.CompletedTask);
        var slow = new TaskCompletionSource();
        var applied = new List<string>();

        var first = state.RunAsync(async ct =>
        {
            await slow.Task;
            ct.ThrowIfCancellationRequested();
            applied.Add("old");
        });
        var second = await state.RunAsync(_ =>
        {
            applied.Add("new");
            return Task.CompletedTask;
        });
        slow.SetResult();

        Assert.True(second);
        Assert.False(await first); // 追い越された古い読込は false
        Assert.Equal(new[] { "new" }, applied);
        Assert.False(state.IsLoading);
    }

    [Fact]
    public async Task FirstLoadingAndRefreshing_AreDistinguished()
    {
        var state = new LoadState(() => Task.CompletedTask);
        var gate = new TaskCompletionSource();
        var run = state.RunAsync(_ => gate.Task);
        Assert.True(state.IsFirstLoading);
        Assert.False(state.IsRefreshing);
        gate.SetResult();
        await run;

        var gate2 = new TaskCompletionSource();
        var run2 = state.RunAsync(_ => gate2.Task);
        Assert.False(state.IsFirstLoading);
        Assert.True(state.IsRefreshing);
        gate2.SetResult();
        await run2;
    }

    [Fact]
    public async Task RetryCommand_RunsTheReload()
    {
        var calls = 0;
        var state = new LoadState(() =>
        {
            calls++;
            return Task.CompletedTask;
        });

        await state.RetryCommand.ExecuteAsync();

        Assert.Equal(1, calls);
    }
}

public class CommandTests : VmTest
{
    [Fact]
    public async Task AsyncCommand_PreventsDoubleExecution()
    {
        var gate = new TaskCompletionSource();
        var runs = 0;
        var command = new AsyncCommand(async () =>
        {
            runs++;
            await gate.Task;
        });

        command.Execute(null);
        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute(null));
        command.Execute(null); // 実行中の2回目は無視
        gate.SetResult();
        await Eventually(() => !command.IsRunning);

        Assert.Equal(1, runs);
        Assert.True(command.CanExecute(null));
    }

    [Fact]
    public async Task AsyncCommand_ReportsUnhandledErrors()
    {
        Exception? reported = null;
        void Handler(Exception e) => reported = e;
        AsyncCommand.Errors += Handler;
        try
        {
            new AsyncCommand(() => throw new InvalidOperationException("boom")).Execute(null);
            await Eventually(() => reported is not null);
            Assert.Equal("boom", reported!.Message);
        }
        finally
        {
            AsyncCommand.Errors -= Handler;
        }
    }

    [Fact]
    public void RelayCommand_RespectsCanExecute()
    {
        var allowed = false;
        var runs = 0;
        var command = new RelayCommand(() => runs++, () => allowed);
        command.Execute(null);
        allowed = true;
        command.Execute(null);
        Assert.Equal(1, runs);
    }

    [Fact]
    public void Debouncer_RunsOnlyTheLastActionAfterTheDelay()
    {
        var debouncer = new Debouncer(TimeSpan.FromMilliseconds(300));
        var log = new List<string>();

        debouncer.Run(() => log.Add("a"));
        debouncer.Run(() => log.Add("ab"));
        debouncer.Run(() => log.Add("abc"));
        Assert.Empty(log); // 入力中は実行しない
        ManualTimer.FireAll();

        Assert.Equal(new[] { "abc" }, log);
        Assert.Equal(TimeSpan.FromMilliseconds(300), ManualTimer.All.Last().Interval);
    }
}

public class PagerTests : VmTest
{
    [Fact]
    public void Summary_And_Buttons()
    {
        var pager = new PagerViewModel(5, () => Task.CompletedTask);
        Assert.False(pager.IsVisible);

        pager.Apply(T.Page(2, 5, 12, "x"));

        Assert.True(pager.IsVisible);
        Assert.Equal("12件中 6～10件", pager.Summary);
        Assert.Equal("2 / 3", pager.PageText);
        Assert.True(pager.PrevCommand.CanExecute(null));
        Assert.True(pager.NextCommand.CanExecute(null));

        pager.Apply(T.Page(3, 5, 12, "x"));
        Assert.Equal("12件中 11～12件", pager.Summary);
        Assert.False(pager.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task Next_MovesPageAndReloads()
    {
        var reloads = 0;
        var pager = new PagerViewModel(5, () =>
        {
            reloads++;
            return Task.CompletedTask;
        });
        pager.Apply(T.Page(1, 5, 11, "x"));

        await pager.NextCommand.ExecuteAsync();

        Assert.Equal(2, pager.Page);
        Assert.Equal(1, reloads);
        Assert.False(pager.PrevCommand.CanExecute(null) && pager.Page == 1);
    }

    [Fact]
    public void Reset_GoesBackToFirstPageWithoutReloading()
    {
        var reloads = 0;
        var pager = new PagerViewModel(5, () =>
        {
            reloads++;
            return Task.CompletedTask;
        });
        pager.Apply(T.Page(3, 5, 30, "x"));

        pager.Reset();

        Assert.Equal(1, pager.Page);
        Assert.Equal(0, reloads);
    }
}

public class OptionTests
{
    [Fact]
    public void ParsesKeys()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, new Option(id.ToString(), "x").AsGuid);
        Assert.Null(Option.All.AsGuid);
        Assert.Equal(InspectionStatus.Returned, new Option("Returned", "差戻し").AsEnum<InspectionStatus>());
        Assert.Null(Option.All.AsEnum<InspectionStatus>());
        Assert.True(Option.Unselected.IsEmpty);
        Assert.Equal("差戻し", new Option("Returned", "差戻し").ToString()); // コンボボックスには表示名を出す
    }

    [Fact]
    public void Find_UsesKey_AndRecordsCompareByValue()
    {
        var items = Option.WithAll([new Option("a", "A"), new Option("b", "B")]);
        Assert.Equal(3, items.Count);
        Assert.Same(Option.All, items[0]);
        Assert.Equal(new Option("b", "B"), Option.Find(items, "b"));
        Assert.Same(Option.All, Option.Find(items, null));
        Assert.Null(Option.Find(items, "z"));
    }
}

public class FormDialogTests : VmTest
{
    private sealed class Probe(Func<Task> submit, Func<bool>? validate = null) : FormDialogViewModel("t", "保存")
    {
        public string? NameError => FieldError("name");

        protected override bool Validate() => validate?.Invoke() ?? true;

        protected override Task SubmitCoreAsync() => submit();
    }

    [Fact]
    public async Task Success_ClosesWithTrue()
    {
        var d = new Probe(() => Task.CompletedTask);
        await d.SubmitCommand.ExecuteAsync();
        Assert.True(await d.Result);
    }

    [Fact]
    public async Task ValidationError_StaysOpen_WithMessageAndFieldError()
    {
        var d = new Probe(() => throw ApiError.FromResponse(422, """{"code":"validation_failed","detail":"入力内容を確認してください。","errors":{"name":["工場名は必須です。"]}}"""));
        var changed = new List<string?>();
        d.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await d.SubmitCommand.ExecuteAsync();

        Assert.False(d.Result.IsCompleted);
        Assert.Equal("入力内容を確認してください。", d.ErrorMessage);
        Assert.Equal("工場名は必須です。", d.NameError);
        Assert.Contains("NameError", changed); // 画面の項目別エラーが更新される
        Assert.False(d.IsBusy);
    }

    [Fact]
    public async Task ResubmitClearsPreviousErrors()
    {
        var fail = true;
        var d = new Probe(() => fail ? throw ApiError.FromResponse(422, """{"errors":{"name":["x"]}}""") : Task.CompletedTask);
        await d.SubmitCommand.ExecuteAsync();
        Assert.NotNull(d.NameError);

        fail = false;
        await d.SubmitCommand.ExecuteAsync();

        Assert.Null(d.NameError);
        Assert.Null(d.ErrorMessage);
        Assert.True(await d.Result);
    }

    [Fact]
    public async Task ValidateFalse_DoesNotSubmit()
    {
        var submitted = false;
        var d = new Probe(() =>
        {
            submitted = true;
            return Task.CompletedTask;
        }, () => false);

        await d.SubmitCommand.ExecuteAsync();

        Assert.False(submitted);
        Assert.False(d.Result.IsCompleted);
    }

    [Fact]
    public async Task CannotCancelWhileSubmitting()
    {
        var gate = new TaskCompletionSource();
        var d = new Probe(() => gate.Task);
        var submit = d.SubmitCommand.ExecuteAsync();

        Assert.True(d.IsBusy);
        Assert.False(d.CanCancel);
        d.Cancel();
        Assert.False(d.Result.IsCompleted); // 送信中は閉じない
        gate.SetResult();
        await submit;
        Assert.True(await d.Result);
    }

    [Fact]
    public void ConfirmDialog_ClosesWithChoice()
    {
        var yes = new ConfirmDialogViewModel("t", "m", "OK");
        yes.ConfirmCommand.Execute(null);
        Assert.True(yes.Result.Result);
        var no = new ConfirmDialogViewModel("t", "m", "OK", danger: true);
        no.CancelCommand.Execute(null);
        Assert.False(no.Result.Result);
        Assert.True(no.IsDanger);
        Assert.False(no.IsNotDanger);
    }
}
