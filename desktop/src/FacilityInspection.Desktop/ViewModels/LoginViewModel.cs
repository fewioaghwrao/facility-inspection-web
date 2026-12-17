using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Infrastructure;

namespace FacilityInspection.Desktop.ViewModels;

/// <summary>ログイン（WEB-COM-001）。接続先（サーバーの URL）もここで設定する。</summary>
public sealed class LoginViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly AppSettings _settings;
    private string _loginId;
    private string _password = string.Empty;
    private bool _showPassword;
    private bool _isSubmitting;
    private string? _errorMessage;
    private string? _infoMessage;

    public LoginViewModel(MainWindowViewModel main, AppSettings settings)
    {
        _main = main;
        _settings = settings;
        _loginId = settings.LastLoginId ?? string.Empty;
        _errorMessage = settings.ConfigError;
        LoginCommand = new AsyncCommand(LoginAsync, () => CanSubmit);
    }

    /// <summary>接続先（appsettings.json の Api:BaseUrl）。画面では変えない。</summary>
    public string ServerUrl => _settings.ServerUrl;

    public string ServerSummary => ApiClient.TryParseServerUrl(ServerUrl, out var uri) ? $"接続先：{uri.Authority}" : $"接続先の URL が正しくありません（{ServerUrl}）";

    public string LoginId
    {
        get => _loginId;
        set
        {
            if (SetProperty(ref _loginId, value))
            {
                LoginCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string Password
    {
        get => _password;
        set
        {
            if (SetProperty(ref _password, value))
            {
                LoginCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool ShowPassword
    {
        get => _showPassword;
        set
        {
            if (SetProperty(ref _showPassword, value))
            {
                OnPropertyChanged(nameof(ShowPasswordLabel));
            }
        }
    }

    public string ShowPasswordLabel => ShowPassword ? "隠す" : "表示";

    public bool IsSubmitting
    {
        get => _isSubmitting;
        private set
        {
            if (SetProperty(ref _isSubmitting, value))
            {
                OnPropertyChanged(nameof(SubmitText));
                LoginCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string SubmitText => IsSubmitting ? "確認しています…" : "ログイン";

    public string? ErrorMessage
    {
        get => _errorMessage;
        set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(HasInfo));
            }
        }
    }

    public bool HasError => ErrorMessage is not null;

    /// <summary>「ログアウトしました。」など。</summary>
    public string? InfoMessage
    {
        get => _infoMessage;
        set
        {
            if (SetProperty(ref _infoMessage, value))
            {
                OnPropertyChanged(nameof(HasInfo));
            }
        }
    }

    public bool HasInfo => InfoMessage is not null && ErrorMessage is null;

    public AsyncCommand LoginCommand { get; }

    private bool CanSubmit => !IsSubmitting && LoginId.Trim().Length > 0 && Password.Length > 0 && ApiClient.TryParseServerUrl(ServerUrl, out _);

    private async Task LoginAsync()
    {
        if (!ApiClient.TryParseServerUrl(ServerUrl, out var baseUri))
        {
            ErrorMessage = $"appsettings.json の Api:BaseUrl が正しくありません（{ServerUrl}）。";
            return;
        }

        ErrorMessage = null;
        IsSubmitting = true;
        var api = _main.CreateApi(baseUri);
        Me me;
        try
        {
            me = await api.Auth.LoginAsync(LoginId.Trim(), Password);
            if (me.Role is null)
            {
                // ロールのない担当者は使える画面がない
                try
                {
                    await api.Auth.LogoutAsync();
                }
                catch (ApiError)
                {
                }

                api.Dispose();
                ErrorMessage = "この担当者にはロールが設定されていません。保全管理者に確認してください。";
                return;
            }

        }
        catch (Exception e)
        {
            api.Dispose();
            ErrorMessage = e is ApiError { Status: 0 }
                ? $"サーバー（{baseUri.Authority}）に接続できません。接続先とネットワークを確認してください。"
                : ErrorMessages.For(e);
            return;
        }
        finally
        {
            IsSubmitting = false;
        }

        _settings.LastLoginId = LoginId.Trim();
        _settings.Save();
        Password = string.Empty;
        await _main.StartSessionAsync(api, me);
    }
}
