using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;

namespace FacilityInspection.Desktop.ViewModels.Member;

/// <summary>点検担当ダッシュボード／予定カレンダー（MEM-101）。左にカレンダー、右に選んだ日の点検。</summary>
public sealed class MemberHomeViewModel : PageViewModel
{
    private IReadOnlyList<ScheduleCardViewModel> _cards = [];
    private int _totalCount;

    public MemberHomeViewModel(Session session, DateOnly? date = null)
        : base(session)
    {
        Today = session.Today;
        SelectedDate = date ?? Today;
        Calendar = new MonthCalendarViewModel(session.Api, Today, SelectedDate);
        Calendar.SelectedDateChanged += d =>
        {
            SelectedDate = d;
            OnPropertiesChanged(nameof(DayTitle), nameof(EmptyTitle));
            _ = ReloadDayAsync();
        };
        DayLoad = new LoadState(ReloadDayAsync);
        DayLoad.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasCards), nameof(CountText));
    }

    public override string NavKey => "member-home";

    public DateOnly Today { get; }

    public DateOnly SelectedDate { get; private set; }

    public MonthCalendarViewModel Calendar { get; }

    public LoadState DayLoad { get; }

    public string DayTitle => SelectedDate == Today ? "今日の点検" : $"{Format.DateJa(SelectedDate)}の点検";

    public string CountText => DayLoad.HasLoaded ? $"{_totalCount}件" : string.Empty;

    public string EmptyTitle => $"{Format.DateJa(SelectedDate)}に割り当てられた点検はありません";

    public IReadOnlyList<ScheduleCardViewModel> Cards
    {
        get => _cards;
        private set
        {
            if (SetProperty(ref _cards, value))
            {
                OnPropertiesChanged(nameof(IsEmpty), nameof(HasCards));
            }
        }
    }

    public bool IsEmpty => DayLoad.HasLoaded && !DayLoad.HasError && Cards.Count == 0;

    public bool HasCards => Cards.Count > 0;

    public override async Task OnNavigatedToAsync()
        => await Task.WhenAll(Calendar.ReloadAsync(), ReloadDayAsync());

    public Task ReloadDayAsync() => DayLoad.RunAsync(async ct =>
    {
        var date = SelectedDate;
        var page = await Api.Schedules.SearchAsync(new ScheduleSearch(From: date, To: date, PageSize: 100, Sort: "equipment"), ct);
        ct.ThrowIfCancellationRequested();
        _totalCount = page.TotalCount;
        Cards = page.Items.Select(s => new ScheduleCardViewModel(this, s)).ToList();
        OnPropertiesChanged(nameof(CountText), nameof(IsEmpty));
    });

    /// <summary>点検札の操作（開始・再開・結果を見る）。</summary>
    internal async Task OpenAsync(ScheduleCardViewModel card)
    {
        var s = card.Schedule;
        card.Message = null;
        // 実施中・完了済みはそのまま開く。未実施・差戻しは開始（再開）してから開く
        if (s.InspectionId is { } id && s.InspectionStatus is InspectionStatus.InProgress or InspectionStatus.Completed or InspectionStatus.Approved)
        {
            await Session.NavigateAsync(new InspectionEntryViewModel(Session, id));
            return;
        }

        if (s.InspectionStatus == InspectionStatus.NotStarted || s.InspectionId is null)
        {
            // 誤操作を防ぐため、初回の開始だけ確認する
            var ok = await Session.ConfirmAsync(
                "点検を開始しますか？",
                "開始すると状態が「実施中」になります。何も入力していなければ、入力画面の「開始を取り消す」で元に戻せます。",
                "開始する",
                subject: $"{s.EquipmentCode} {s.EquipmentName}");
            if (!ok)
            {
                return;
            }
        }

        card.IsStarting = true;
        try
        {
            var detail = await Api.Schedules.StartAsync(s.Id, s.InspectionRevision);
            await Session.NavigateAsync(new InspectionEntryViewModel(Session, detail.Id, detail));
        }
        catch (Exception e)
        {
            card.Message = ErrorMessages.For(e);
            _ = ReloadDayAsync();
            _ = Calendar.ReloadAsync();
        }
        finally
        {
            card.IsStarting = false;
        }
    }
}

/// <summary>日別予定の点検札（WEB-MEM-002）。そのまま開始・再開できる。</summary>
public sealed class ScheduleCardViewModel : ObservableObject
{
    private string? _message;
    private bool _isStarting;

    public ScheduleCardViewModel(MemberHomeViewModel owner, Schedule s)
    {
        Schedule = s;
        Place = $"{s.FactorySiteName} {s.LocationName}";
        TemplateText = $"{s.TemplateName}（第{s.TemplateVersion}版）";
        (ActionLabel, IsPrimary) = s.InspectionStatus switch
        {
            InspectionStatus.NotStarted => ("点検を開始", true),
            InspectionStatus.InProgress => ("入力を再開", true),
            InspectionStatus.Returned => ("差戻しを修正", true),
            _ => ("結果を見る", false),
        };
        OpenCommand = new AsyncCommand(() => owner.OpenAsync(this));
    }

    public Schedule Schedule { get; }

    public string Place { get; }

    public string TemplateText { get; }

    public bool HasNotes => !string.IsNullOrWhiteSpace(Schedule.Notes);

    public string ActionLabel { get; }

    public bool IsPrimary { get; }

    public bool IsSecondary => !IsPrimary;

    public string ButtonText => IsStarting ? "開いています…" : ActionLabel;

    public bool IsStarting
    {
        get => _isStarting;
        set
        {
            if (SetProperty(ref _isStarting, value))
            {
                OnPropertyChanged(nameof(ButtonText));
            }
        }
    }

    public string? Message
    {
        get => _message;
        set
        {
            if (SetProperty(ref _message, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => Message is not null;

    public AsyncCommand OpenCommand { get; }
}
