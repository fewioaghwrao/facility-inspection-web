using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels;
using FacilityInspection.Desktop.Views;

namespace FacilityInspection.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var platform = new PlatformDialogs();
            var vm = new MainWindowViewModel(AppSettings.Load(), platform, new AvaloniaImageDecoder());
            var window = new MainWindow { DataContext = vm };
            platform.Attach(window);
            desktop.MainWindow = window;

            // コマンドの中で処理されなかった例外は、落とさずに画面で知らせる
            AsyncCommand.Errors += e => Dispatcher.UIThread.Post(() => window.ShowUnhandled(e));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
