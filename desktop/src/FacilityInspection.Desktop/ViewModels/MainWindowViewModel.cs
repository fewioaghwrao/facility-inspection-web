using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.ViewModels;

/// <summary>ウィンドウ全体：ログイン画面かシェルのどちらかを出し、その上にダイアログを重ねる。</summary>
public sealed class MainWindowViewModel : ObservableObject, IDialogHost
{
    private readonly Stack<DialogViewModel> _dialogs = new();
    private ObservableObject _content;
    private ApiClient? _api;
    private Session? _session;
    private bool _expiring;

    private readonly Func<Uri, ApiClient> _apiFactory;

    public MainWindowViewModel(AppSettings settings, IFileDialogs files, IImageDecoder? images = null, Func<Uri, ApiClient>? apiFactory = null)
    {
        Settings = settings;
        Files = files;
        Images = images ?? new AvaloniaImageDecoder();
        _apiFactory = apiFactory ?? (uri => new ApiClient(uri));
        _content = new LoginViewModel(this, settings);
    }

    public AppSettings Settings { get; }

    public IFileDialogs Files { get; }

    public IImageDecoder Images { get; }

    /// <summary>API クライアントを作る（テストでは偽の HTTP を使う）。</summary>
    public ApiClient CreateApi(Uri baseAddress) => _apiFactory(baseAddress);

    /// <summary>テスト用：業務日の今日を固定する。</summary>
    public Func<DateOnly>? Today { get; init; }

    /// <summary>LoginViewModel または ShellViewModel。</summary>
    public ObservableObject Content
    {
        get => _content;
        private set => SetProperty(ref _content, value);
    }

    public DialogViewModel? Dialog => _dialogs.Count > 0 ? _dialogs.Peek() : null;

    public bool HasDialog => _dialogs.Count > 0;

    public bool IsSignedIn => _session is not null;

    public bool HasUnsavedChanges => (Content as ShellViewModel)?.HasUnsavedChanges ?? false;

    public string WindowTitle => _session is null ? "設備点検" : $"設備点検 - {_session.Me.DisplayName}（{_session.Api.BaseAddress.Authority}）";

    /// <summary>ダイアログを重ねて出し、閉じるまで待つ。</summary>
    public Task<bool> ShowDialogAsync(DialogViewModel dialog)
    {
        _dialogs.Push(dialog);
        dialog.Closed += OnDialogClosed;
        RaiseDialogChanged();
        return dialog.Result;
    }

    /// <summary>Esc キー。</summary>
    public void CancelDialog() => Dialog?.Cancel();

    /// <summary>ログインに成功した。以後の API はこのクライアント（Cookie を持っている）で呼ぶ。</summary>
    public async Task StartSessionAsync(ApiClient api, Me me)
    {
        if (!ReferenceEquals(_api, api))
        {
            _api?.Dispose();
        }

        _api = api;
        _expiring = false;
        api.SessionExpired += OnSessionExpired;
        _session = new Session(this, api, me, Files, Images, Today);
        var shell = new ShellViewModel(_session, LogoutAsync);
        Content = shell;
        OnPropertiesChanged(nameof(IsSignedIn), nameof(WindowTitle));
        await shell.StartAsync();
    }

    /// <summary>ログアウトしてログイン画面へ戻る。サーバーに届かなくても、この端末の認証状態は消す。</summary>
    public async Task LogoutAsync()
    {
        var api = _api;
        if (api is not null && _session is not null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await api.Auth.LogoutAsync(cts.Token);
            }
            catch (Exception)
            {
                // 通信できなくても続ける（Cookie はこのクライアントと一緒に捨てる）
            }
        }

        EndSession(new LoginViewModel(this, Settings) { InfoMessage = "ログアウトしました。" });
    }

    /// <summary>終了時のログアウト（サーバー側のセッションも消す。待つのは最大2秒）。</summary>
    public async Task LogoutOnExitAsync()
    {
        if (_api is { } api && _session is not null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await api.Auth.LogoutAsync(cts.Token);
            }
            catch (Exception)
            {
                // 終了を優先する
            }
        }
    }

    private void OnSessionExpired(object? sender, EventArgs e)
    {
        Ui.Thread.Post(() =>
        {
            if (_expiring || !ReferenceEquals(sender, _api) || _session is null)
            {
                return;
            }

            _expiring = true;
            EndSession(new LoginViewModel(this, Settings)
            {
                ErrorMessage = "ログインの有効期限が切れたか、別の操作でログアウトされました。もう一度ログインしてください。",
            });
        });
    }

    private void EndSession(LoginViewModel login)
    {
        if (_api is not null)
        {
            _api.SessionExpired -= OnSessionExpired;
            _api.Dispose();
            _api = null;
        }

        while (_dialogs.Count > 0)
        {
            var d = _dialogs.Pop();
            d.Closed -= OnDialogClosed;
            d.Close(false);
        }

        RaiseDialogChanged();
        _session = null;
        Content = login;
        OnPropertiesChanged(nameof(IsSignedIn), nameof(WindowTitle));
    }

    private void OnDialogClosed(object? sender, EventArgs e)
    {
        if (sender is DialogViewModel dialog)
        {
            dialog.Closed -= OnDialogClosed;
            if (_dialogs.Count > 0 && ReferenceEquals(_dialogs.Peek(), dialog))
            {
                _dialogs.Pop();
            }
            else
            {
                var rest = _dialogs.Where(d => !ReferenceEquals(d, dialog)).Reverse().ToList();
                _dialogs.Clear();
                foreach (var d in rest)
                {
                    _dialogs.Push(d);
                }
            }
        }

        RaiseDialogChanged();
    }

    private void RaiseDialogChanged() => OnPropertiesChanged(nameof(Dialog), nameof(HasDialog));
}
