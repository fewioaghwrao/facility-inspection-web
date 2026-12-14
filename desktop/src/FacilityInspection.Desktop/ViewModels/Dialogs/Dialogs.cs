using System.Reflection;
using Avalonia.Media.Imaging;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;

namespace FacilityInspection.Desktop.ViewModels.Dialogs;

/// <summary>
/// ウィンドウ内に重ねて出すダイアログ。<see cref="Result"/> を待つと閉じたときの結果（確定＝true）が返る。
/// 別ウィンドウにしないのは、macOS／Linux でもフォーカスや最前面の扱いを OS に左右されないようにするため。
/// </summary>
public abstract class DialogViewModel : ObservableObject
{
    private readonly TaskCompletionSource<bool> _result = new();

    public Task<bool> Result => _result.Task;

    public event EventHandler? Closed;

    /// <summary>Esc で閉じてよいか（送信中は閉じない）。</summary>
    public virtual bool CanCancel => true;

    public void Close(bool result)
    {
        if (_result.TrySetResult(result))
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Cancel()
    {
        if (CanCancel)
        {
            Close(false);
        }
    }
}

/// <summary>確認ダイアログ（ConfirmDialog）。必要なら確認用のチェックボックスを1つ出せる。</summary>
public sealed class ConfirmDialogViewModel : DialogViewModel
{
    private bool _isChecked;

    public ConfirmDialogViewModel(string title, string message, string confirmLabel, string cancelLabel = "やめる", bool danger = false)
    {
        Title = title;
        Message = message;
        ConfirmLabel = confirmLabel;
        CancelLabel = cancelLabel;
        IsDanger = danger;
        ConfirmCommand = new RelayCommand(() => Close(true));
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public string Title { get; }

    public string Message { get; }

    /// <summary>太字で出す対象（設備名など）。</summary>
    public string? Subject { get; init; }

    /// <summary>赤字で出す注意。</summary>
    public string? Warning { get; init; }

    /// <summary>補足（通常の文字）。</summary>
    public string? Note { get; init; }

    public string ConfirmLabel { get; }

    public string CancelLabel { get; }

    public bool IsDanger { get; }

    public bool IsNotDanger => !IsDanger;

    public string? CheckLabel { get; init; }

    public bool HasCheck => CheckLabel is not null;

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }

    public RelayCommand ConfirmCommand { get; }

    public RelayCommand CancelCommand { get; }
}

/// <summary>
/// 入力フォーム付きのダイアログ（FormDialog）。送信中は閉じられない。
/// サーバーのエラーは本文の先頭にまとめて出し、項目別のエラーは「～Error」という名前の string プロパティで出す
/// （派生クラスは <c>public string? NameError =&gt; FieldError("name");</c> のように書く）。
/// </summary>
public abstract class FormDialogViewModel : DialogViewModel
{
    private bool _isBusy;
    private string? _errorMessage;
    private ApiError? _apiError;

    protected FormDialogViewModel(string title, string submitLabel, bool danger = false)
    {
        Title = title;
        SubmitLabel = submitLabel;
        IsDanger = danger;
        SubmitCommand = new AsyncCommand(SubmitAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(Cancel, () => !IsBusy);
    }

    public string Title { get; }

    public string SubmitLabel { get; }

    public string SubmitText => IsBusy ? "処理しています…" : SubmitLabel;

    public bool IsDanger { get; }

    public bool IsNotDanger => !IsDanger;

    public bool IsWide { get; init; }

    public double DialogWidth => IsWide ? 760 : 520;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(SubmitText));
                CancelCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public override bool CanCancel => !IsBusy;

    public string? ErrorMessage
    {
        get => _errorMessage;
        protected set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasErrorMessage));
            }
        }
    }

    public bool HasErrorMessage => ErrorMessage is not null;

    public AsyncCommand SubmitCommand { get; }

    public RelayCommand CancelCommand { get; }

    /// <summary>送信する。失敗したら ApiError などを投げる（ダイアログは開いたまま、エラーを表示する）。</summary>
    protected abstract Task SubmitCoreAsync();

    /// <summary>送信前の画面チェック。止めるときは ErrorMessage を設定して false。</summary>
    protected virtual bool Validate() => true;

    protected string? FieldError(string field) => _apiError?.FieldError(field);

    private async Task SubmitAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = null;
        SetApiError(null);
        if (!Validate())
        {
            return;
        }

        IsBusy = true;
        try
        {
            await SubmitCoreAsync();
            IsBusy = false;
            Close(true);
        }
        catch (Exception e)
        {
            SetApiError(e as ApiError);
            ErrorMessage = ErrorMessages.For(e);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetApiError(ApiError? error)
    {
        _apiError = error;
        foreach (var p in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.PropertyType == typeof(string) && p.Name.EndsWith("Error", StringComparison.Ordinal))
            {
                OnPropertyChanged(p.Name);
            }
        }
    }
}

/// <summary>写真の拡大表示と保存。</summary>
public sealed class PhotoViewerDialogViewModel : DialogViewModel
{
    private readonly PlatformDialogs _platform;
    private readonly byte[] _content;
    private string? _message;

    public PhotoViewerDialogViewModel(PlatformDialogs platform, InspectionPhoto photo, string itemName, byte[] content, Bitmap image)
    {
        _platform = platform;
        _content = content;
        Image = image;
        Title = photo.Caption ?? $"{itemName}の写真";
        Info = $"{Format.DateTimeJa(photo.CapturedAtUtc)} 撮影・{Format.Bytes(photo.FileSize)}・{image.PixelSize.Width}×{image.PixelSize.Height}";
        FileName = $"{itemName}-{photo.DisplayOrder + 1}{ExtensionFor(photo.ContentType)}";
        CloseCommand = new RelayCommand(() => Close(false));
        SaveCommand = new AsyncCommand(SaveAsync);
    }

    public string Title { get; }

    public string Info { get; }

    public string FileName { get; }

    public Bitmap Image { get; }

    public string? Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public RelayCommand CloseCommand { get; }

    public AsyncCommand SaveCommand { get; }

    private async Task SaveAsync()
    {
        try
        {
            if (await _platform.SaveAsync(FileName, _content))
            {
                Message = "保存しました。";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"保存できませんでした：{e.Message}";
        }
    }

    private static string ExtensionFor(string contentType) => contentType switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        _ => ".jpg",
    };
}
