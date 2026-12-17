using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.ViewModels;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.Views;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;

    public MainWindow()
    {
        InitializeComponent();
#if DEBUG
        this.AttachDevTools();
#endif
        AddHandler(KeyDownEvent, OnPreviewKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    /// <summary>コマンドで処理されなかった例外を知らせる。</summary>
    public void ShowUnhandled(Exception e)
    {
        if (ViewModel is { } vm)
        {
            _ = vm.ShowDialogAsync(new ConfirmDialogViewModel("エラーが発生しました", ErrorMessages.For(e), "閉じる") { Note = e.GetType().Name });
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // Esc でダイアログを閉じる（送信中は閉じない）
        if (e.Key == Key.Escape && ViewModel is { HasDialog: true } vm)
        {
            vm.CancelDialog();
            e.Handled = true;
        }
    }

    /// <summary>未保存の入力があれば確認し、終了時はサーバー側のセッションも消す（共有端末対策）。</summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || ViewModel is not { } vm || !vm.IsSignedIn)
        {
            return;
        }

        e.Cancel = true;
        if (vm.HasUnsavedChanges)
        {
            var ok = await vm.ShowDialogAsync(new ConfirmDialogViewModel(
                "保存していない入力があります",
                "終了すると、保存していない入力は失われます。",
                "保存せずに終了",
                "画面に戻る",
                danger: true));
            if (!ok)
            {
                return;
            }
        }

        _closeConfirmed = true;
        await vm.LogoutOnExitAsync();
        Close();
    }
}
