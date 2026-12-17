using System.Windows.Input;
using FacilityInspection.Desktop.Infrastructure;

namespace FacilityInspection.Desktop.ViewModels.Common;

public enum NoticeKind { Info, Error, Stale }

/// <summary>画面上部のお知らせ（成功・エラー・他端末更新）。stale のときは再読込ボタンを出す。</summary>
public sealed class NoticeViewModel(NoticeKind kind, string text, string? actionLabel = null, ICommand? action = null)
{
    public NoticeKind Kind { get; } = kind;
    public string Text { get; } = text;
    public string? ActionLabel { get; } = actionLabel;
    public ICommand? Action { get; } = action;
    public bool HasAction => Action is not null;
    public bool IsInfo => Kind == NoticeKind.Info;
    public bool IsProblem => Kind != NoticeKind.Info;

    public static NoticeViewModel Info(string text) => new(NoticeKind.Info, text);

    public static NoticeViewModel Error(string text) => new(NoticeKind.Error, text);

    public static NoticeViewModel Error(Exception e) => new(NoticeKind.Error, Client.Api.ErrorMessages.For(e));
}

/// <summary>選択肢（コンボボックス用）。Key は ID・列挙名、空文字は「すべて／未選択」。</summary>
public sealed record Option(string Key, string Label)
{
    public static readonly Option All = new(string.Empty, "すべて");
    public static readonly Option Unselected = new(string.Empty, "選択してください");

    public bool IsEmpty => Key.Length == 0;

    public Guid? AsGuid => Guid.TryParse(Key, out var g) ? g : null;

    public TEnum? AsEnum<TEnum>()
        where TEnum : struct, Enum
        => Enum.TryParse<TEnum>(Key, out var v) ? v : null;

    public override string ToString() => Label;

    public static List<Option> WithAll(IEnumerable<Option> items) => [All, .. items];

    public static List<Option> WithUnselected(IEnumerable<Option> items) => [Unselected, .. items];

    /// <summary>選択肢を入れ替えたあとも同じキーを選び直す。</summary>
    public static Option? Find(IEnumerable<Option> items, string? key) => items.FirstOrDefault(o => o.Key == (key ?? string.Empty));
}

/// <summary>サーバーサイドページング（WEB-COM-005）。</summary>
public sealed class PagerViewModel : ObservableObject
{
    private readonly Func<Task> _reload;
    private int _page = 1;
    private int _pageSize;
    private int _totalCount;

    public PagerViewModel(int pageSize, Func<Task> reload)
    {
        _pageSize = pageSize;
        _reload = reload;
        PrevCommand = new AsyncCommand(() => Go(Page - 1), () => Page > 1);
        NextCommand = new AsyncCommand(() => Go(Page + 1), () => Page < PageCount);
    }

    public int Page
    {
        get => _page;
        set
        {
            if (SetProperty(ref _page, value))
            {
                Refresh();
            }
        }
    }

    public int PageSize => _pageSize;

    public int TotalCount => _totalCount;

    public int PageCount => Math.Max(1, (int)Math.Ceiling(_totalCount / (double)_pageSize));

    public bool IsVisible => _totalCount > 0;

    public string Summary => _totalCount == 0
        ? string.Empty
        : $"{_totalCount}件中 {(_page - 1) * _pageSize + 1}～{Math.Min(_totalCount, _page * _pageSize)}件";

    public string PageText => $"{_page} / {PageCount}";

    public AsyncCommand PrevCommand { get; }

    public AsyncCommand NextCommand { get; }

    public void Apply<T>(Client.Api.Paged<T> paged)
    {
        _page = paged.Page;
        _pageSize = paged.PageSize;
        _totalCount = paged.TotalCount;
        OnPropertyChanged(nameof(Page));
        Refresh();
    }

    /// <summary>条件を変えたときは1ページ目に戻す（再読込はしない）。</summary>
    public void Reset()
    {
        _page = 1;
        OnPropertyChanged(nameof(Page));
    }

    private async Task Go(int page)
    {
        Page = page;
        await _reload();
    }

    private void Refresh()
    {
        OnPropertiesChanged(nameof(PageCount), nameof(TotalCount), nameof(IsVisible), nameof(Summary), nameof(PageText));
        PrevCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }
}
