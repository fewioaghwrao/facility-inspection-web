using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.ViewModels;

/// <summary>
/// ログイン中の利用者の文脈。画面（ViewModel）はここから API・ダイアログ・画面遷移を使う。
/// ログアウトすると捨てる（前の利用者のデータを残さない）。
/// </summary>
public sealed class Session
{
    private readonly IDialogHost _dialogs;
    private readonly Dictionary<string, (DateTime At, object Value)> _options = [];
    private readonly PhotoCache _photos = new(capacity: 80);

    public Session(IDialogHost dialogs, ApiClient api, Me me, IFileDialogs files, IImageDecoder images, Func<DateOnly>? today = null)
    {
        _dialogs = dialogs;
        Api = api;
        Me = me;
        Files = files;
        Images = images;
        _today = today ?? (() => Format.TodayInBusinessZone());
    }

    private readonly Func<DateOnly> _today;

    public ApiClient Api { get; }

    public Me Me { get; }

    public IFileDialogs Files { get; }

    public IImageDecoder Images { get; }

    /// <summary>画面遷移の担当（シェル）。</summary>
    public INavigator? Navigator { get; set; }

    /// <summary>業務日の今日（Asia/Tokyo）。テストでは固定する。</summary>
    public DateOnly Today => _today();

    public Task<bool> ShowAsync(DialogViewModel dialog) => _dialogs.ShowDialogAsync(dialog);

    public Task<bool> ConfirmAsync(string title, string message, string confirmLabel, string cancelLabel = "やめる", bool danger = false, string? subject = null, string? warning = null, string? note = null)
        => ShowAsync(new ConfirmDialogViewModel(title, message, confirmLabel, cancelLabel, danger) { Subject = subject, Warning = warning, Note = note });

    public Task<bool> NavigateAsync(PageViewModel page) => Navigator?.NavigateAsync(page) ?? Task.FromResult(false);

    /// <summary>写真の本体を取得する（取得済みならキャッシュから）。</summary>
    public async Task<byte[]> GetPhotoAsync(InspectionPhoto photo, CancellationToken ct = default)
    {
        if (_photos.TryGet(photo.Id, out var cached))
        {
            return cached;
        }

        var bytes = await Api.Photos.GetContentAsync(photo.ContentUrl, ct);
        _photos.Add(photo.Id, bytes);
        return bytes;
    }

    // ---- 選択肢用の一覧（小規模運用のため最大100件。60秒だけ使い回す）----

    public Task<IReadOnlyList<FactorySite>> SiteOptionsAsync(bool includeInactive = false)
        => CachedAsync($"sites:{includeInactive}", async () => (await Api.Sites.SearchAsync(new ListQuery(PageSize: 100, Sort: "code"), includeInactive)).Items);

    public Task<IReadOnlyList<Operator>> InspectorOptionsAsync()
        => CachedAsync("inspectors", async () => (await Api.Operators.SearchAsync(new ListQuery(PageSize: 100, Sort: "displayName"), Role.Inspector, includeInactive: false)).Items);

    public Task<IReadOnlyList<Operator>> OperatorOptionsAsync()
        => CachedAsync("operators", async () => (await Api.Operators.SearchAsync(new ListQuery(PageSize: 100, Sort: "displayName"), includeInactive: true)).Items);

    public Task<IReadOnlyList<Equipment>> InServiceEquipmentOptionsAsync()
        => CachedAsync("equipments:in-service", async () => (await Api.Equipments.SearchAsync(new ListQuery(PageSize: 100, Sort: "location"), status: EquipmentStatus.InService)).Items);

    public Task<IReadOnlyList<TemplateSummary>> ActiveTemplateOptionsAsync()
        => CachedAsync("templates:active", async () => (await Api.Templates.SearchAsync(new ListQuery(PageSize: 100, Sort: "code"), activeOnly: true)).Items);

    public Task<IReadOnlyList<Location>> ActiveLocationOptionsAsync()
        => CachedAsync("locations:active", async () => (await Api.Locations.SearchAsync(new ListQuery(PageSize: 100, Sort: "code"))).Items);

    /// <summary>マスタを変更したら選択肢を取り直す。</summary>
    public void InvalidateOptions() => _options.Clear();

    private async Task<T> CachedAsync<T>(string key, Func<Task<T>> load)
        where T : class
    {
        if (_options.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < TimeSpan.FromSeconds(60) && hit.Value is T value)
        {
            return value;
        }

        var loaded = await load();
        _options[key] = (DateTime.UtcNow, loaded);
        return loaded;
    }

    /// <summary>写真の本体のキャッシュ（新しく使ったものを残す）。</summary>
    private sealed class PhotoCache(int capacity)
    {
        private readonly LinkedList<(Guid Id, byte[] Bytes)> _order = new();
        private readonly Dictionary<Guid, LinkedListNode<(Guid Id, byte[] Bytes)>> _map = [];

        public bool TryGet(Guid id, out byte[] bytes)
        {
            if (_map.TryGetValue(id, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                bytes = node.Value.Bytes;
                return true;
            }

            bytes = [];
            return false;
        }

        public void Add(Guid id, byte[] bytes)
        {
            if (_map.ContainsKey(id))
            {
                return;
            }

            _map[id] = _order.AddFirst((id, bytes));
            while (_order.Count > capacity)
            {
                var last = _order.Last!;
                _map.Remove(last.Value.Id);
                _order.RemoveLast();
            }
        }
    }
}

/// <summary>画面（ページ）の基底。</summary>
public abstract class PageViewModel : ObservableObject
{
    private Common.NoticeViewModel? _notice;
    private bool _isBusy;

    protected PageViewModel(Session session)
    {
        Session = session;
    }

    public Session Session { get; }

    protected ApiClient Api => Session.Api;

    /// <summary>サイドバーで選択状態にする項目のキー。</summary>
    public abstract string NavKey { get; }

    public Common.NoticeViewModel? Notice
    {
        get => _notice;
        set => SetProperty(ref _notice, value);
    }

    /// <summary>更新系の操作中（ボタンを止める）。</summary>
    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnBusyChanged();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    /// <summary>保存していない入力があるか（画面遷移・ログアウト・終了の前に確認する）。</summary>
    public virtual bool HasUnsavedChanges => false;

    /// <summary>表示されたとき（読み込みを始める）。</summary>
    public virtual Task OnNavigatedToAsync() => Task.CompletedTask;

    /// <summary>別の画面へ移るとき（タイマーを止めるなど）。</summary>
    public virtual void OnNavigatedFrom()
    {
    }

    protected virtual void OnBusyChanged()
    {
    }

    /// <summary>更新系の操作を実行する。例外はお知らせに出す。</summary>
    protected async Task RunBusyAsync(Func<Task> action, Func<Exception, bool>? handle = null)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception e)
        {
            if (handle is null || !handle(e))
            {
                Notice = Common.NoticeViewModel.Error(e);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
