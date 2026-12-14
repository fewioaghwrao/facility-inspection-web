using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Threading;

namespace FacilityInspection.Desktop.Infrastructure;

/// <summary>INotifyPropertyChanged の最小実装（外部の MVVM ライブラリには依存しない）。</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void OnPropertiesChanged(params string[] names)
    {
        foreach (var name in names)
        {
            OnPropertyChanged(name);
        }
    }
}

/// <summary>同期のコマンド。</summary>
public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            execute();
        }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// 非同期のコマンド。実行中は CanExecute が false になり、二重送信を防ぐ。
/// 例外は <see cref="Errors"/> に流す（未処理のまま UI スレッドを落とさない）。
/// </summary>
public sealed class AsyncCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand, INotifyPropertyChanged
{
    private bool _isRunning;

    public event EventHandler? CanExecuteChanged;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>処理されなかった例外の通知先（App で一括表示する）。</summary>
    public static event Action<Exception>? Errors;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            _isRunning = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
            NotifyCanExecuteChanged();
        }
    }

    public bool CanExecute(object? parameter) => !IsRunning && (canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        IsRunning = true;
        try
        {
            await execute();
        }
        catch (Exception e)
        {
            Errors?.Invoke(e);
        }
        finally
        {
            IsRunning = false;
        }
    }

    public Task ExecuteAsync() => execute();

    public void NotifyCanExecuteChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            Dispatcher.UIThread.Post(() => CanExecuteChanged?.Invoke(this, EventArgs.Empty));
        }
    }
}

/// <summary>入力が止まってから実行する（検索欄の打鍵ごとの再検索を避ける）。</summary>
public sealed class Debouncer(TimeSpan delay)
{
    private DispatcherTimer? _timer;

    public void Run(Action action)
    {
        _timer?.Stop();
        _timer = new DispatcherTimer { Interval = delay };
        _timer.Tick += (_, _) =>
        {
            _timer?.Stop();
            action();
        };
        _timer.Start();
    }
}

/// <summary>
/// 一覧などの読込状態（読込中・エラー）。新しい読込を始めたら前の要求は取り消し、古い応答で上書きしない。
/// 画面では <c>&lt;ContentControl Content="{Binding Load}"/&gt;</c> で表示する（LoadStateView）。
/// </summary>
public sealed class LoadState : ObservableObject
{
    private CancellationTokenSource? _cts;
    private bool _isLoading;
    private string? _error;
    private bool _hasLoaded;

    public LoadState(Func<Task> retry)
    {
        RetryCommand = new AsyncCommand(retry);
    }

    /// <summary>読込が終わった（成功・失敗とも）。一覧の「空です」表示などを更新するのに使う。</summary>
    public event Action? Completed;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                OnPropertiesChanged(nameof(IsFirstLoading), nameof(IsRefreshing));
            }
        }
    }

    /// <summary>初回の読込中（大きく表示する）。</summary>
    public bool IsFirstLoading => IsLoading && !HasLoaded;

    /// <summary>表示済みの内容を更新中（小さく表示する）。</summary>
    public bool IsRefreshing => IsLoading && HasLoaded;

    /// <summary>一度でも読み込みに成功したか（初回の読込中だけ大きく表示するため）。</summary>
    public bool HasLoaded
    {
        get => _hasLoaded;
        private set
        {
            if (SetProperty(ref _hasLoaded, value))
            {
                OnPropertiesChanged(nameof(IsFirstLoading), nameof(IsRefreshing));
            }
        }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => Error is not null;

    public AsyncCommand RetryCommand { get; }

    /// <summary>読み込む。取り消された・より新しい読込に追い越されたときは false。</summary>
    public async Task<bool> RunAsync(Func<CancellationToken, Task> work)
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        IsLoading = true;
        Error = null;
        try
        {
            await work(cts.Token);
            if (cts.IsCancellationRequested)
            {
                return false;
            }

            HasLoaded = true;
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception e)
        {
            if (!cts.IsCancellationRequested)
            {
                Error = Client.Api.ErrorMessages.For(e);
            }

            return false;
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                IsLoading = false;
                Completed?.Invoke();
            }
        }
    }

    public void Cancel() => _cts?.Cancel();
}
