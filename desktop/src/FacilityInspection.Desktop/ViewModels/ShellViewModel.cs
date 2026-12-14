using System.Collections.ObjectModel;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Admin;
using FacilityInspection.Desktop.ViewModels.Dialogs;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.ViewModels;

/// <summary>サイドバーの項目。</summary>
public sealed class NavItemViewModel : ObservableObject
{
    private bool _isActive;

    public NavItemViewModel(string key, string label, Func<PageViewModel> create, ShellViewModel shell)
    {
        Key = key;
        Label = label;
        OpenCommand = new AsyncCommand(async () => await shell.NavigateAsync(create()));
    }

    public string Key { get; }

    public string Label { get; }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public AsyncCommand OpenCommand { get; }
}

/// <summary>共通シェル（WEB-COM-003）：左にサイドバー、右に画面。ロールごとにメニューを変える。</summary>
public sealed class ShellViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly Session _session;
    private PageViewModel? _currentPage;

    public ShellViewModel(MainWindowViewModel main, Session session)
    {
        _main = main;
        _session = session;
        session.Shell = this;
        IsManager = session.Me.Role == Role.MaintenanceManager;
        Title = IsManager ? "設備点検（管理）" : "設備点検";

        // 基本設計書 4.1 の画面一覧（承認・差戻し詳細は承認待ちから、点検詳細は実施状況・異常から開く）
        NavItems = IsManager
            ?
            [
                new("dashboard", "ダッシュボード", () => new DashboardViewModel(session), this),
                new("inspections", "点検実施状況", () => InspectionWorklistViewModel.AllInspections(session), this),
                new("approvals", "承認待ち", () => InspectionWorklistViewModel.Approvals(session), this),
                new("not-started", "未実施", () => InspectionWorklistViewModel.NotStarted(session), this),
                new("abnormal", "異常", () => new AbnormalListViewModel(session), this),
                new("schedules", "予定管理", () => new SchedulesViewModel(session), this),
                new("equipments", "設備台帳", () => new EquipmentLedgerViewModel(session), this),
                new("templates", "点検票", () => new TemplatesViewModel(session), this),
                new("operators", "担当者", () => new OperatorsViewModel(session), this),
                new("audit-logs", "操作履歴", () => new AuditLogsViewModel(session), this),
            ]
            :
            [
                new("member-home", "点検予定", () => new MemberHomeViewModel(session), this),
                new("member-inspections", "担当点検一覧", () => new MemberInspectionsViewModel(session), this),
            ];

        LogoutCommand = new AsyncCommand(LogoutAsync);
    }

    public string Title { get; }

    public bool IsManager { get; }

    public string DisplayName => _session.Me.DisplayName;

    public string LoginId => _session.Me.LoginId;

    public string Initial => _session.Me.DisplayName.Length > 0 ? _session.Me.DisplayName[..1] : "?";

    public string RoleLabel => Labels.Role(_session.Me.Role);

    public string ServerLabel => _session.Api.BaseAddress.Authority;

    public ObservableCollection<NavItemViewModel> NavItems { get; }

    public PageViewModel? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public AsyncCommand LogoutCommand { get; }

    public bool HasUnsavedChanges => CurrentPage?.HasUnsavedChanges ?? false;

    /// <summary>最初の画面を開く。</summary>
    public Task StartAsync() => NavItems[0].OpenCommand.ExecuteAsync();

    /// <summary>画面を切り替える。未保存の入力があれば確認し、やめたら false。</summary>
    public async Task<bool> NavigateAsync(PageViewModel page)
    {
        if (CurrentPage is { HasUnsavedChanges: true })
        {
            var leave = await _session.ConfirmAsync(
                "保存していない入力があります",
                "この画面を離れると、保存していない入力は失われます。",
                "保存せずに移動",
                "画面に戻る",
                danger: true);
            if (!leave)
            {
                return false;
            }
        }

        CurrentPage?.OnNavigatedFrom();
        CurrentPage = page;
        foreach (var item in NavItems)
        {
            item.IsActive = item.Key == page.NavKey;
        }

        await page.OnNavigatedToAsync();
        return true;
    }

    private async Task LogoutAsync()
    {
        var dialog = new LogoutDialogViewModel(_session.Me, HasUnsavedChanges);
        if (!await _session.ShowAsync(dialog))
        {
            return;
        }

        CurrentPage?.OnNavigatedFrom();
        await _main.LogoutAsync();
    }
}

/// <summary>ログアウト確認。ログイン者を示し、未保存の入力があれば警告する。</summary>
public sealed class LogoutDialogViewModel : DialogViewModel
{
    public LogoutDialogViewModel(Me me, bool unsaved)
    {
        DisplayName = me.DisplayName;
        Initial = me.DisplayName.Length > 0 ? me.DisplayName[..1] : "?";
        Detail = me.Role is null ? me.LoginId : $"{me.LoginId}・{Labels.Role(me.Role)}";
        HasUnsaved = unsaved;
        ConfirmLabel = unsaved ? "保存せずにログアウト" : "ログアウト";
        CancelLabel = unsaved ? "画面に戻る" : "やめる";
        ConfirmCommand = new RelayCommand(() => Close(true));
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public string DisplayName { get; }

    public string Initial { get; }

    public string Detail { get; }

    public bool HasUnsaved { get; }

    public bool IsSaved => !HasUnsaved;

    public string ConfirmLabel { get; }

    public string CancelLabel { get; }

    public RelayCommand ConfirmCommand { get; }

    public RelayCommand CancelCommand { get; }
}
