using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.ViewModels.Admin;

/// <summary>期間・工場の絞り込み（未実施・承認待ち・異常・実施状況で共通）。</summary>
public sealed class WorklistFilterViewModel : ObservableObject
{
    private readonly Action _changed;
    private IReadOnlyList<Option> _sites = [Option.All];
    private Option? _site = Option.All;
    private DateTime? _from;
    private DateTime? _to;

    public WorklistFilterViewModel(Action changed, DateOnly? defaultTo = null)
    {
        _changed = changed;
        _to = Dates.ToDateTime(defaultTo);
    }

    public IReadOnlyList<Option> Sites
    {
        get => _sites;
        private set => SetProperty(ref _sites, value);
    }

    public Option? Site
    {
        get => _site;
        set
        {
            if (SetProperty(ref _site, value) && value is not null)
            {
                _changed();
            }
        }
    }

    public DateTime? From
    {
        get => _from;
        set
        {
            if (SetProperty(ref _from, value))
            {
                _changed();
            }
        }
    }

    public DateTime? To
    {
        get => _to;
        set
        {
            if (SetProperty(ref _to, value))
            {
                _changed();
            }
        }
    }

    public async Task LoadSitesAsync(Session session)
    {
        try
        {
            var sites = await session.SiteOptionsAsync();
            var key = _site?.Key;
            _sites = Option.WithAll(sites.Select(s => new Option(s.Id.ToString(), $"{s.Name}（{s.Code}）")));
            OnPropertyChanged(nameof(Sites));
            _site = Option.Find(_sites, key) ?? Option.All;
            OnPropertyChanged(nameof(Site));
        }
        catch (ApiError)
        {
            // 選択肢が取れなくても一覧は使える
        }
    }

    public WorklistSearch ToSearch(int page, int pageSize, string? sort = null)
        => new(Dates.ToDateOnly(From), Dates.ToDateOnly(To), Site?.AsGuid, null, page, pageSize, sort);
}

public enum WorklistKind { All, Approvals, NotStarted }

/// <summary>点検実施状況（ADM-202）・承認待ち（ADM-206）・未実施（ADM-205）。</summary>
public sealed class InspectionWorklistViewModel : PageViewModel
{
    private readonly WorklistKind _kind;
    private Option? _status;
    private IReadOnlyList<InspectionRowViewModel> _rows = [];

    private InspectionWorklistViewModel(Session session, WorklistKind kind, InspectionStatus? status = null)
        : base(session)
    {
        _kind = kind;
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(5, ReloadAsync);
        // 未実施は既定で今日までの予定（期限が来ているもの）
        Filter = new WorklistFilterViewModel(FilterChanged, kind == WorklistKind.NotStarted ? session.Today : null);
        StatusOptions = Option.WithAll(Labels.InspectionStatuses.Select(s => new Option(s.ToString(), Labels.Status(s).Label)));
        _status = Option.Find(StatusOptions, status?.ToString()) ?? Option.All;
        (Title, Description, EmptyTitle) = kind switch
        {
            WorklistKind.Approvals => ("承認待ち", "完了した点検を古い順に並べています。結果を確認して承認または差戻しを行います。", "承認待ちの点検はありません"),
            WorklistKind.NotStarted => ("未実施", "取消されていない予定のうち、まだ開始されていない点検です。既定では今日までの予定を表示します。", "未実施の点検はありません"),
            _ => ("点検実施状況", "すべての点検の状態を確認します。行を選ぶと結果を表示します。", "条件に合う点検はありません"),
        };
    }

    public static InspectionWorklistViewModel AllInspections(Session s, InspectionStatus? status = null) => new(s, WorklistKind.All, status);

    public static InspectionWorklistViewModel Approvals(Session s) => new(s, WorklistKind.Approvals);

    public static InspectionWorklistViewModel NotStarted(Session s) => new(s, WorklistKind.NotStarted);

    public override string NavKey => _kind switch
    {
        WorklistKind.Approvals => "approvals",
        WorklistKind.NotStarted => "not-started",
        _ => "inspections",
    };

    public string Title { get; }

    public string Description { get; }

    public string EmptyTitle { get; }

    public bool ShowStatusFilter => _kind == WorklistKind.All;

    public bool ShowNotStartedHint => _kind == WorklistKind.NotStarted && Rows.Count > 0;

    public IReadOnlyList<Option> StatusOptions { get; }

    public Option? Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public WorklistFilterViewModel Filter { get; }

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<InspectionRowViewModel> Rows
    {
        get => _rows;
        private set
        {
            if (SetProperty(ref _rows, value))
            {
                OnPropertiesChanged(nameof(IsEmpty), nameof(ShowNotStartedHint));
            }
        }
    }

    public bool IsEmpty => Load.HasLoaded && !Load.HasError && Rows.Count == 0;

    public bool HasRows => Rows.Count > 0;

    public override async Task OnNavigatedToAsync()
        => await Task.WhenAll(Filter.LoadSitesAsync(Session), ReloadAsync());

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        Paged<InspectionListItem> page;
        switch (_kind)
        {
            case WorklistKind.Approvals:
                page = await Api.Inspections.ApprovalPendingAsync(Filter.ToSearch(Pager.Page, Pager.PageSize), ct);
                break;
            case WorklistKind.NotStarted:
                page = await Api.Inspections.NotStartedAsync(Filter.ToSearch(Pager.Page, Pager.PageSize), ct);
                break;
            default:
                var f = Filter.ToSearch(Pager.Page, Pager.PageSize);
                page = await Api.Inspections.SearchAsync(
                    new InspectionSearch(Status?.AsEnum<InspectionStatus>(), f.FactorySiteId, From: f.From, To: f.To, Page: f.Page, PageSize: f.PageSize, Sort: "dateDesc"),
                    ct);
                break;
        }

        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        var style = _kind switch
        {
            WorklistKind.Approvals => InspectionRowStyle.Completed,
            WorklistKind.NotStarted => InspectionRowStyle.Assignee,
            _ => InspectionRowStyle.Default,
        };
        Func<InspectionListItem, Task>? open = _kind == WorklistKind.NotStarted ? null : OpenAsync;
        Rows = page.Items.Select(i => new InspectionRowViewModel(i, style, open)).ToList();
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });

    private void FilterChanged()
    {
        Pager.Reset();
        _ = ReloadAsync();
    }

    private Task OpenAsync(InspectionListItem item)
        => item.InspectionId is { } id
            ? Session.NavigateAsync(new InspectionReviewViewModel(Session, id, _kind == WorklistKind.Approvals ? ReviewBack.Approvals : ReviewBack.Inspections))
            : Task.CompletedTask;
}

/// <summary>異常一覧（ADM-204 / WEB-ADM-005）。項目単位。</summary>
public sealed class AbnormalListViewModel : PageViewModel
{
    private IReadOnlyList<AbnormalRowViewModel> _rows = [];

    public AbnormalListViewModel(Session session)
        : base(session)
    {
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(5, ReloadAsync);
        Filter = new WorklistFilterViewModel(() =>
        {
            Pager.Reset();
            _ = ReloadAsync();
        });
    }

    public override string NavKey => "abnormal";

    public WorklistFilterViewModel Filter { get; }

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<AbnormalRowViewModel> Rows
    {
        get => _rows;
        private set
        {
            if (SetProperty(ref _rows, value))
            {
                OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
            }
        }
    }

    public bool IsEmpty => Load.HasLoaded && !Load.HasError && Rows.Count == 0;

    public bool HasRows => Rows.Count > 0;

    public override async Task OnNavigatedToAsync()
        => await Task.WhenAll(Filter.LoadSitesAsync(Session), ReloadAsync());

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var page = await Api.Inspections.AbnormalAsync(Filter.ToSearch(Pager.Page, Pager.PageSize), ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(a => new AbnormalRowViewModel(a, () => Session.NavigateAsync(new InspectionReviewViewModel(Session, a.InspectionId, ReviewBack.Abnormal)))).ToList();
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });
}

public sealed class AbnormalRowViewModel(AbnormalResult a, Func<Task> open)
{
    public string Equipment { get; } = $"{a.EquipmentCode} {a.EquipmentName}";
    public string ItemName { get; } = a.ItemName;
    public string ValueText { get; } = Labels.AbnormalValue(a, withRange: true);
    public string Sub { get; } = $"{Format.DateJa(a.ScheduledDate)}・{a.FactorySiteName} {a.LocationName}・{a.PerformedByOperatorName ?? "—"}"
                                 + (a.PhotoCount > 0 ? $"・写真 {a.PhotoCount}枚" : string.Empty);
    public InspectionStatus Status { get; } = a.Status;
    public string? Comment { get; } = string.IsNullOrWhiteSpace(a.Comment) ? null : $"コメント：{a.Comment}";
    public bool HasComment => Comment is not null;
    public AsyncCommand OpenCommand { get; } = new(open);
}
