using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels;
using FacilityInspection.Desktop.ViewModels.Admin;
using FacilityInspection.Desktop.ViewModels.Dialogs;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.Tests;

/// <summary>ログイン・ログアウト・セッション切れ・シェルの画面遷移。</summary>
public class SessionTests : VmTest
{
    private readonly string _userFile = Path.Combine(Path.GetTempPath(), $"fi-test-{Guid.NewGuid():N}.json");

    private MainWindowViewModel Main(string serverUrl = "https://facility-api.example.com/")
        => new(new AppSettings { ServerUrl = serverUrl, UserFilePath = _userFile }, Files, new NullImages(), uri => new ApiClient(uri, Server)) { Today = () => Today };

    private void ManagerHome()
    {
        Server.On("POST", "/auth/login", new Me(T.MeId, "admin", "保全 管理", Role.MaintenanceManager));
        Server.On("GET", "/dashboard", T.Dashboard(Today));
    }

    private static async Task LoginAsync(MainWindowViewModel main, string id = "admin", string password = "Admin1234!")
    {
        var login = Assert.IsType<LoginViewModel>(main.Content);
        login.LoginId = id;
        login.Password = password;
        await login.LoginCommand.ExecuteAsync();
    }

    [Fact]
    public void Login_RequiresIdAndPassword()
    {
        var login = Assert.IsType<LoginViewModel>(Main().Content);
        Assert.False(login.LoginCommand.CanExecute(null));
        login.LoginId = "  ";
        login.Password = "x";
        Assert.False(login.LoginCommand.CanExecute(null)); // 空白だけの ID は不可
        login.LoginId = "admin";
        Assert.True(login.LoginCommand.CanExecute(null));
    }

    [Fact]
    public async Task Login_AsManager_OpensDashboard_AndRemembersLoginId()
    {
        ManagerHome();
        var main = Main();

        await LoginAsync(main, " admin ");

        var shell = Assert.IsType<ShellViewModel>(main.Content);
        Assert.True(main.IsSignedIn);
        Assert.IsType<DashboardViewModel>(shell.CurrentPage);
        Assert.Equal(10, shell.NavItems.Count);
        Assert.True(shell.NavItems[0].IsActive);
        Assert.Contains("\"loginId\":\"admin\"", Server.Single("POST", "/auth/login").Body); // 前後の空白は除いて送る
        Assert.Contains("admin", File.ReadAllText(_userFile));
        Assert.DoesNotContain("Admin1234!", File.ReadAllText(_userFile)); // パスワードは保存しない
    }

    [Fact]
    public async Task Login_AsInspector_OpensSchedule()
    {
        Server.On("POST", "/auth/login", new Me(T.MeId, "inspector1", "点検 一郎", Role.Inspector));
        Server.On("GET", "/schedules/calendar", Array.Empty<ScheduleCalendarDay>());
        Server.On("GET", "/schedules", T.Page<Schedule>());
        var main = Main();

        await LoginAsync(main, "inspector1");

        var shell = Assert.IsType<ShellViewModel>(main.Content);
        Assert.IsType<MemberHomeViewModel>(shell.CurrentPage);
        Assert.Equal(new[] { "点検予定", "担当点検一覧" }, shell.NavItems.Select(n => n.Label).ToArray());
        Assert.Equal("設備点検", shell.Title);
    }

    [Fact]
    public async Task Login_Failure_ShowsServerMessage_AndStaysOnLogin()
    {
        Server.Fail("POST", "/auth/login", 401, "unauthenticated", "ログインIDまたはパスワードが正しくありません。");
        var main = Main();

        await LoginAsync(main);

        var login = Assert.IsType<LoginViewModel>(main.Content);
        Assert.Equal("ログインIDまたはパスワードが正しくありません。", login.ErrorMessage);
        Assert.False(main.IsSignedIn);
        Assert.Equal("Admin1234!", login.Password); // 打ち直さずに再試行できる
    }

    [Fact]
    public async Task Login_NetworkError_NamesTheServer()
    {
        Server.On("POST", "/auth/login", _ => throw new HttpRequestException("refused"));
        var main = Main();

        await LoginAsync(main);

        var login = Assert.IsType<LoginViewModel>(main.Content);
        Assert.Equal("サーバー（facility-api.example.com）に接続できません。接続先とネットワークを確認してください。", login.ErrorMessage);
    }

    [Fact]
    public async Task Login_WithoutRole_IsRejected_AndLogsOut()
    {
        Server.On("POST", "/auth/login", new Me(T.MeId, "norole", "ロールなし", null));
        Server.On("POST", "/auth/logout", (object?)null);
        var main = Main();

        await LoginAsync(main, "norole");

        Assert.IsType<LoginViewModel>(main.Content);
        Assert.Equal("この担当者にはロールが設定されていません。保全管理者に確認してください。", ((LoginViewModel)main.Content).ErrorMessage);
        Assert.Single(Server.To("POST", "/auth/logout"));
    }

    [Fact]
    public void Login_InvalidConfiguredUrl_CannotSubmit()
    {
        var login = Assert.IsType<LoginViewModel>(Main("ftp://bad").Content);
        login.LoginId = "a";
        login.Password = "b";
        Assert.False(login.LoginCommand.CanExecute(null));
    }

    [Fact]
    public async Task SessionExpired_ReturnsToLogin_WithMessage()
    {
        ManagerHome();
        var main = Main();
        await LoginAsync(main);
        Server.Fail("GET", "/dashboard", 401, "unauthenticated", "ログインが必要です。");

        var shell = (ShellViewModel)main.Content;
        await ((DashboardViewModel)shell.CurrentPage!).ReloadAsync();

        var login = Assert.IsType<LoginViewModel>(main.Content);
        Assert.StartsWith("ログインの有効期限が切れた", login.ErrorMessage);
        Assert.False(main.IsSignedIn);
    }

    [Fact]
    public async Task Logout_CallsServer_AndShowsLoggedOut()
    {
        ManagerHome();
        Server.On("POST", "/auth/logout", (object?)null);
        var main = Main();
        await LoginAsync(main);
        var shell = (ShellViewModel)main.Content;

        var logout = shell.LogoutCommand.ExecuteAsync();
        var dialog = Assert.IsType<LogoutDialogViewModel>(main.Dialog);
        Assert.False(dialog.HasUnsaved);
        Assert.Equal("ログアウト", dialog.ConfirmLabel);
        dialog.ConfirmCommand.Execute(null);
        await logout;

        var login = Assert.IsType<LoginViewModel>(main.Content);
        Assert.Equal("ログアウトしました。", login.InfoMessage);
        Assert.Single(Server.To("POST", "/auth/logout"));
        Assert.False(main.HasDialog);
    }

    [Fact]
    public async Task Logout_WhenServerIsDown_StillSignsOutLocally()
    {
        ManagerHome();
        Server.On("POST", "/auth/logout", _ => throw new HttpRequestException("down"));
        var main = Main();
        await LoginAsync(main);

        await main.LogoutAsync();

        Assert.IsType<LoginViewModel>(main.Content);
    }

    [Fact]
    public async Task DialogStack_ShowsTopmost_AndEscapeCancels()
    {
        var main = Main();
        var first = new ConfirmDialogViewModel("1", "m", "OK");
        var second = new ConfirmDialogViewModel("2", "m", "OK");
        var r1 = main.ShowDialogAsync(first);
        var r2 = main.ShowDialogAsync(second);
        Assert.Same(second, main.Dialog);

        main.CancelDialog();
        Assert.False(await r2);
        Assert.Same(first, main.Dialog);
        first.ConfirmCommand.Execute(null);
        Assert.True(await r1);
        Assert.False(main.HasDialog);
    }
}

/// <summary>シェル：画面遷移と未保存の確認。</summary>
public class ShellTests : VmTest
{
    private sealed class DirtyPage(Session s) : PageViewModel(s)
    {
        public bool Dirty { get; set; } = true;

        public bool Left { get; private set; }

        public override string NavKey => "templates";

        public override bool HasUnsavedChanges => Dirty;

        public override void OnNavigatedFrom() => Left = true;
    }

    private sealed class PlainPage(Session s, string key) : PageViewModel(s)
    {
        public override string NavKey => key;
    }

    [Fact]
    public async Task Navigate_WithUnsavedInput_AsksFirst_AndStaysWhenDeclined()
    {
        var session = Manager();
        var shell = new ShellViewModel(session, () => Task.CompletedTask);
        var dirty = new DirtyPage(session);
        await shell.NavigateAsync(dirty);
        Dialogs.Decline();

        var moved = await shell.NavigateAsync(new PlainPage(session, "operators"));

        Assert.False(moved);
        Assert.Same(dirty, shell.CurrentPage);
        Assert.False(dirty.Left);
        Assert.Equal("保存せずに移動", Dialogs.Last<ConfirmDialogViewModel>().ConfirmLabel);
    }

    [Fact]
    public async Task Navigate_WithUnsavedInput_MovesWhenAccepted_AndHighlightsNav()
    {
        var session = Manager();
        var shell = new ShellViewModel(session, () => Task.CompletedTask);
        var dirty = new DirtyPage(session);
        await shell.NavigateAsync(dirty);

        var moved = await shell.NavigateAsync(new PlainPage(session, "operators"));

        Assert.True(moved);
        Assert.True(dirty.Left);
        Assert.Equal("operators", shell.NavItems.Single(n => n.IsActive).Key);
    }

    [Fact]
    public async Task Navigate_WithoutChanges_DoesNotAsk()
    {
        var session = Manager();
        var shell = new ShellViewModel(session, () => Task.CompletedTask);
        await shell.NavigateAsync(new DirtyPage(session) { Dirty = false });

        await shell.NavigateAsync(new PlainPage(session, "dashboard"));

        Assert.Empty(Dialogs.Shown);
    }

    [Fact]
    public async Task Logout_WithUnsavedInput_WarnsAndOffersToGoBack()
    {
        var session = Manager();
        var loggedOut = false;
        var shell = new ShellViewModel(session, () =>
        {
            loggedOut = true;
            return Task.CompletedTask;
        });
        await shell.NavigateAsync(new DirtyPage(session));
        Dialogs.Decline();

        await shell.LogoutCommand.ExecuteAsync();

        var dialog = Dialogs.Last<LogoutDialogViewModel>();
        Assert.True(dialog.HasUnsaved);
        Assert.Equal("保存せずにログアウト", dialog.ConfirmLabel);
        Assert.Equal("画面に戻る", dialog.CancelLabel);
        Assert.False(loggedOut);
    }

    [Fact]
    public void Shell_ShowsUserInfo()
    {
        var shell = new ShellViewModel(Inspector(), () => Task.CompletedTask);
        Assert.Equal("点", shell.Initial);
        Assert.Equal("点検担当者", shell.RoleLabel);
        Assert.False(shell.IsManager);
    }
}
