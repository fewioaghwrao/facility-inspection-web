using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FacilityInspection.Desktop.ViewModels;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.Infrastructure;

// ViewModel が Avalonia（UI スレッド・タイマー・画像）や OS のダイアログに直接触らないための差し替え口。
// アプリでは下の Avalonia 実装を使い、テストではすぐに実行する偽物・手で進めるタイマーに差し替える。

/// <summary>UI スレッドへの切り替え。</summary>
public interface IUiThread
{
    bool CheckAccess();

    void Post(Action action);
}

/// <summary>UI スレッドで動くタイマー（自動更新・入力の待ち合わせ）。</summary>
public interface IUiTimer
{
    event EventHandler? Tick;

    bool IsRunning { get; }

    void Start();

    void Stop();
}

/// <summary>写真の画像を作る（認可付き API から取得したバイト列を表示用にする）。</summary>
public interface IImageDecoder
{
    Task<Bitmap?> DecodeThumbnailAsync(byte[] content, int width);

    Task<Bitmap?> DecodeAsync(byte[] content);
}

/// <summary>OS のファイル選択・保存ダイアログ。</summary>
public interface IFileDialogs
{
    /// <summary>写真を1枚選ぶ。大きすぎるファイルは <see cref="FileTooLargeException"/>。やめたら null。</summary>
    Task<PickedFile?> PickImageAsync(long maxBytes);

    Task<bool> SaveAsync(string suggestedName, byte[] content);
}

/// <summary>ウィンドウ内のダイアログ表示。</summary>
public interface IDialogHost
{
    Task<bool> ShowDialogAsync(DialogViewModel dialog);
}

/// <summary>画面遷移（未保存の確認を含む）。</summary>
public interface INavigator
{
    Task<bool> NavigateAsync(PageViewModel page);
}

/// <summary>UI スレッドとタイマーの入口。既定は Avalonia の実装。</summary>
public static class Ui
{
    public static IUiThread Thread { get; set; } = new AvaloniaUiThread();

    public static Func<TimeSpan, IUiTimer> CreateTimer { get; set; } = interval => new AvaloniaUiTimer(interval);
}

public sealed class AvaloniaUiThread : IUiThread
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}

public sealed class AvaloniaUiTimer : IUiTimer
{
    private readonly DispatcherTimer _timer;

    public AvaloniaUiTimer(TimeSpan interval)
    {
        _timer = new DispatcherTimer { Interval = interval };
        _timer.Tick += (_, e) => Tick?.Invoke(this, e);
    }

    public event EventHandler? Tick;

    public bool IsRunning { get; private set; }

    public void Start()
    {
        IsRunning = true;
        _timer.Start();
    }

    public void Stop()
    {
        IsRunning = false;
        _timer.Stop();
    }
}

public sealed class AvaloniaImageDecoder : IImageDecoder
{
    public Task<Bitmap?> DecodeThumbnailAsync(byte[] content, int width) => Task.Run<Bitmap?>(() =>
    {
        using var stream = new MemoryStream(content);
        return Bitmap.DecodeToWidth(stream, width);
    });

    public Task<Bitmap?> DecodeAsync(byte[] content) => Task.Run<Bitmap?>(() =>
    {
        using var stream = new MemoryStream(content);
        return new Bitmap(stream);
    });
}
