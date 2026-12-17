using System.Collections.ObjectModel;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;

namespace FacilityInspection.Desktop.ViewModels.Common;

/// <summary>月間予定カレンダー（WEB-MEM-001）。日ごとに件数と未着手の有無を出す。</summary>
public sealed class MonthCalendarViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly DateOnly _today;
    private DateOnly _month;
    private DateOnly _selected;

    public MonthCalendarViewModel(ApiClient api, DateOnly today, DateOnly selected)
    {
        _api = api;
        _today = today;
        _selected = selected;
        _month = Format.FirstOfMonth(selected);
        Load = new LoadState(ReloadAsync);
        PrevCommand = new AsyncCommand(() => MoveAsync(-1));
        NextCommand = new AsyncCommand(() => MoveAsync(1));
        TodayCommand = new AsyncCommand(async () =>
        {
            Select(_today);
            await MoveToAsync(Format.FirstOfMonth(_today));
        });
        BuildCells([]);
    }

    /// <summary>日付が選ばれた。</summary>
    public event Action<DateOnly>? SelectedDateChanged;

    public string Title => $"{_month.Year}年{_month.Month}月";

    public DateOnly SelectedDate => _selected;

    public ObservableCollection<CalendarCellViewModel> Cells { get; } = [];

    public LoadState Load { get; }

    public AsyncCommand PrevCommand { get; }

    public AsyncCommand NextCommand { get; }

    public AsyncCommand TodayCommand { get; }

    public void Select(DateOnly date)
    {
        if (_selected == date)
        {
            return;
        }

        _selected = date;
        foreach (var c in Cells)
        {
            c.IsSelected = c.Date == date;
        }

        OnPropertyChanged(nameof(SelectedDate));
        SelectedDateChanged?.Invoke(date);
    }

    /// <summary>選んだ日を含む月を表示する（予定の保存後など）。</summary>
    public async Task ShowDateAsync(DateOnly date)
    {
        Select(date);
        await MoveToAsync(Format.FirstOfMonth(date));
    }

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var from = _month;
        var to = Format.LastOfMonth(_month);
        var days = await _api.Schedules.CalendarAsync(from, to, ct: ct);
        ct.ThrowIfCancellationRequested();
        BuildCells(days);
    });

    private Task MoveAsync(int delta) => MoveToAsync(_month.AddMonths(delta));

    private async Task MoveToAsync(DateOnly month)
    {
        if (month != _month)
        {
            _month = month;
            OnPropertyChanged(nameof(Title));
            BuildCells([]);
        }

        await ReloadAsync();
    }

    private void BuildCells(IReadOnlyList<ScheduleCalendarDay> days)
    {
        var byDate = days.ToDictionary(d => d.Date);
        Cells.Clear();
        var leading = (int)_month.DayOfWeek;
        for (var i = 0; i < leading; i++)
        {
            Cells.Add(CalendarCellViewModel.CreateBlank());
        }

        var last = DateTime.DaysInMonth(_month.Year, _month.Month);
        for (var d = 1; d <= last; d++)
        {
            var date = new DateOnly(_month.Year, _month.Month, d);
            byDate.TryGetValue(date, out var day);
            Cells.Add(new CalendarCellViewModel(date, day, date == _today, date == _selected, Select));
        }
    }
}

/// <summary>カレンダーの1日。</summary>
public sealed class CalendarCellViewModel : ObservableObject
{

    private bool _isSelected;

    public CalendarCellViewModel(DateOnly date, ScheduleCalendarDay? day, bool isToday, bool isSelected, Action<DateOnly> select)
    {
        Date = date;
        IsBlank = false;
        IsToday = isToday;
        _isSelected = isSelected;
        DayText = date.Day.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var open = day is null ? 0 : day.NotStarted + day.InProgress + day.Returned;
        HasOpen = open > 0;
        SubText = day is null ? string.Empty : open > 0 ? $"残{open}" : $"{day.Total}件";
        IsSunday = date.DayOfWeek == DayOfWeek.Sunday;
        IsSaturday = date.DayOfWeek == DayOfWeek.Saturday;
        ToolTip = $"{Format.DateJa(date)}{(day is null ? "、予定なし" : $"、予定{day.Total}件{(open > 0 ? $"、未完了{open}件" : string.Empty)}")}";
        SelectCommand = new RelayCommand(() => select(date));
    }

    private CalendarCellViewModel()
    {
        IsBlank = true;
        DayText = string.Empty;
        SubText = string.Empty;
        ToolTip = string.Empty;
        SelectCommand = new RelayCommand(() => { });
    }

    /// <summary>月初の曜日に合わせるための空白マス（同じインスタンスを使い回さない）。</summary>
    public static CalendarCellViewModel CreateBlank() => new();

    public DateOnly? Date { get; }

    public bool IsBlank { get; }

    public bool IsDay => !IsBlank;

    public bool IsToday { get; }

    public bool IsSunday { get; }

    public bool IsSaturday { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string DayText { get; }

    /// <summary>未着手・実施中・差戻しの件数（残）または予定件数。</summary>
    public string SubText { get; }

    public bool HasOpen { get; }

    public string ToolTip { get; }

    public RelayCommand SelectCommand { get; }
}
