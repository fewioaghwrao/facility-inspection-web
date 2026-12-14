using Avalonia.Threading;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Controls;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.ViewModels.Admin;

/// <summary>管理者ダッシュボード（ADM-201 / WEB-ADM-001）。1分ごとに更新する。</summary>
public sealed class DashboardViewModel : PageViewModel
{
    private readonly DispatcherTimer _timer;
    private DateOnly _date;
    private Dashboard? _data;

    public DashboardViewModel(Session session)
        : base(session)
    {
        Today = session.Today;
        _date = Today;
        Load = new LoadState(ReloadAsync);
        PrevDayCommand = new AsyncCommand(() => SetDateAsync(_date.AddDays(-1)));
        NextDayCommand = new AsyncCommand(() => SetDateAsync(_date.AddDays(1)));
        TodayCommand = new AsyncCommand(() => SetDateAsync(Today));
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _timer.Tick += (_, _) => _ = ReloadAsync();
    }

    public override string NavKey => "dashboard";

    public DateOnly Today { get; }

    public LoadState Load { get; }

    public string Heading => _date == Today ? "今日の点検状況" : $"{Format.DateJa(_date)}の点検状況";

    public bool IsNotToday => _date != Today;

    /// <summary>日付選択（CalendarDatePicker）。</summary>
    public DateTime? PickerDate
    {
        get => _date.ToDateTime(TimeOnly.MinValue);
        set
        {
            if (value is { } v)
            {
                _ = SetDateAsync(DateOnly.FromDateTime(v));
            }
        }
    }

    public bool HasData => _data is not null;

    // ---- 進捗 ----
    public string RateText => _data?.Today.ProgressRate is { } r ? $"{Math.Round(r * 100)}%" : "—";

    public string RateNote => _data is { } d ? $"予定 {d.Today.Total}件のうち 実施済み {d.Today.Completed + d.Today.Approved}件" : string.Empty;

    public bool HasPlans => _data?.Today.Total > 0;

    public bool HasNoPlans => _data is not null && _data.Today.Total == 0;

    public IReadOnlyList<BarSegment> Segments { get; private set; } = [];

    // ---- 対応が必要なもの ----
    public IReadOnlyList<MetricViewModel> Metrics { get; private set; } = [];

    public IReadOnlyList<PendingApprovalRow> PendingApprovals { get; private set; } = [];

    public bool HasNoPendingApprovals => _data is not null && PendingApprovals.Count == 0;

    public IReadOnlyList<RecentAbnormalRow> RecentAbnormal { get; private set; } = [];

    public bool HasNoRecentAbnormal => _data is not null && RecentAbnormal.Count == 0;

    public string TrendTitle => $"直近{Trend.Count}日の予定と実施";

    public IReadOnlyList<TrendDayViewModel> Trend { get; private set; } = [];

    public string GeneratedText => _data is { } d ? $"集計 {Format.DateTimeJa(d.GeneratedAtUtc)}（1分ごとに更新）" : string.Empty;

    public AsyncCommand PrevDayCommand { get; }

    public AsyncCommand NextDayCommand { get; }

    public AsyncCommand TodayCommand { get; }

    public override Task OnNavigatedToAsync()
    {
        _timer.Start();
        return ReloadAsync();
    }

    public override void OnNavigatedFrom() => _timer.Stop();

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var data = await Api.Dashboard.GetAsync(_date, ct);
        ct.ThrowIfCancellationRequested();
        Apply(data);
    });

    private async Task SetDateAsync(DateOnly date)
    {
        if (date == _date)
        {
            return;
        }

        _date = date;
        OnPropertiesChanged(nameof(Heading), nameof(IsNotToday), nameof(PickerDate));
        await ReloadAsync();
    }

    private void Apply(Dashboard d)
    {
        _data = d;
        var t = d.Today;
        Segments =
        [
            new(Labels.Status(InspectionStatus.Approved).Label, t.Approved, Palette.Safe),
            new(Labels.Status(InspectionStatus.Completed).Label, t.Completed, Palette.Primary),
            new(Labels.Status(InspectionStatus.InProgress).Label, t.InProgress, Palette.Caution),
            new(Labels.Status(InspectionStatus.Returned).Label, t.Returned, Palette.Danger),
            new(Labels.Status(InspectionStatus.NotStarted).Label, t.NotStarted, Palette.SteelDeep),
        ];
        Metrics =
        [
            new("承認待ち", d.ApprovalPending, "完了済みで承認を待っている点検", false, () => Session.NavigateAsync(InspectionWorklistViewModel.Approvals(Session))),
            new("期限超過の未実施", d.OverdueNotStarted, $"{Format.DateJa(d.Date, false)}より前の予定", d.OverdueNotStarted > 0, () => Session.NavigateAsync(InspectionWorklistViewModel.NotStarted(Session))),
            new("差戻し中", d.AwaitingRework, $"期限超過の実施中 {d.OverdueInProgress}件", false, () => Session.NavigateAsync(InspectionWorklistViewModel.AllInspections(Session, InspectionStatus.Returned))),
            new("異常", d.Abnormal.ResultCount, $"{Format.DateJa(d.Abnormal.From, false)}～ の{d.Abnormal.InspectionCount}点検", d.Abnormal.ResultCount > 0, () => Session.NavigateAsync(new AbnormalListViewModel(Session))),
        ];
        PendingApprovals = d.PendingApprovals.Select(p => new PendingApprovalRow(p, () => OpenReviewAsync(p.InspectionId, true))).ToList();
        RecentAbnormal = d.RecentAbnormal.Select(a => new RecentAbnormalRow(a, () => OpenReviewAsync(a.InspectionId, false))).ToList();
        var max = Math.Max(1, d.Trend.Count == 0 ? 1 : d.Trend.Max(x => x.Total));
        Trend = d.Trend.Select(x => new TrendDayViewModel(x, max)).ToList();
        OnPropertiesChanged(
            nameof(HasData), nameof(RateText), nameof(RateNote), nameof(HasPlans), nameof(HasNoPlans), nameof(Segments), nameof(Metrics),
            nameof(PendingApprovals), nameof(HasNoPendingApprovals), nameof(RecentAbnormal), nameof(HasNoRecentAbnormal), nameof(Trend),
            nameof(TrendTitle), nameof(GeneratedText));
    }

    private Task OpenReviewAsync(Guid? inspectionId, bool fromApprovals)
        => inspectionId is { } id
            ? Session.NavigateAsync(new InspectionReviewViewModel(Session, id, fromApprovals ? ReviewBack.Approvals : ReviewBack.Dashboard))
            : Task.CompletedTask;
}

public sealed class MetricViewModel(string label, int value, string note, bool alert, Func<Task> open)
{
    public string Label { get; } = label;
    public string ValueText { get; } = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string Note { get; } = note;
    public bool IsAlert { get; } = alert;
    public AsyncCommand OpenCommand { get; } = new(open);
}

public sealed class PendingApprovalRow(InspectionListItem item, Func<Task> open)
{
    public string Code { get; } = item.EquipmentCode;
    public string Name { get; } = item.EquipmentName;
    public string Sub { get; } = $"{item.PerformedByOperatorName}・完了 {Format.DateTimeJa(item.CompletedAtUtc)}";
    public string? AbnormalText { get; } = item.AbnormalCount > 0 ? $"▲ 異常 {item.AbnormalCount}" : null;
    public bool HasAbnormal => AbnormalText is not null;
    public AsyncCommand OpenCommand { get; } = new(open);
}

public sealed class RecentAbnormalRow(AbnormalResult a, Func<Task> open)
{
    public string Code { get; } = a.EquipmentCode;
    public string ItemName { get; } = a.ItemName;
    public string ValueText { get; } = Labels.AbnormalValue(a, withRange: false);
    public string Sub { get; } = $"{Format.DateJa(a.ScheduledDate)}・{a.LocationName}";
    public InspectionStatus Status { get; } = a.Status;
    public AsyncCommand OpenCommand { get; } = new(open);
}

/// <summary>日別の予定件数（薄い棒）と実施済み件数（濃い棒）。</summary>
public sealed class TrendDayViewModel(TrendDay day, int max)
{
    private const double BarHeight = 96;

    public double TotalHeight { get; } = BarHeight * day.Total / max;
    public double DoneHeight { get; } = BarHeight * day.Done / max;
    public string DateText { get; } = Format.DateJa(day.Date, false);
    public string CountText { get; } = $"{day.Done}/{day.Total}";
}
