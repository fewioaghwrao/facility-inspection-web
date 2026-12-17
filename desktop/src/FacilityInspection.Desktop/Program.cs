using Avalonia;

namespace FacilityInspection.Desktop;

internal static class Program
{
    // Avalonia の初期化前に Avalonia の API や SynchronizationContext を使うものを書かないこと
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // デザイナー（IDE のプレビュー）からも使う
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
