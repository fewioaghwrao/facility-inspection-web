using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.ViewModels.Admin;

/// <summary>予定管理カレンダー（ADM-210 / WEB-ADM-011）。変更・取消は点検の開始前だけできる。</summary>
public sealed class SchedulesViewModel : PageViewModel
{
    private DateOnly _selected;
    private bool _includeCancelled;
    private int _totalCount;
    private IReadOnlyList<AdminScheduleRow> _rows = [];

    public SchedulesViewModel(Session session)
        : base(session)
    {
        Today = session.Today;
        _selected = Today;
        Calendar = new MonthCalendarViewModel(session.Api, Today, Today);
        Calendar.SelectedDateChanged += d =>
        {
            _selected = d;
            OnPropertiesChanged(nameof(DayTitle));
            _ = ReloadDayAsync();
        };
        DayLoad = new LoadState(ReloadDayAsync);
        DayLoad.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows), nameof(CountText));
        AddCommand = new AsyncCommand(() => EditAsync(null));
    }

    public override string NavKey => "schedules";

    public DateOnly Today { get; }

    public MonthCalendarViewModel Calendar { get; }

    public LoadState DayLoad { get; }

    public string DayTitle => _selected == Today ? "今日の予定" : $"{Format.DateJa(_selected)}の予定";

    public string CountText => DayLoad.HasLoaded ? $"{_totalCount}件" : string.Empty;

    public bool IncludeCancelled
    {
        get => _includeCancelled;
        set
        {
            if (SetProperty(ref _includeCancelled, value))
            {
                _ = ReloadDayAsync();
            }
        }
    }

    public IReadOnlyList<AdminScheduleRow> Rows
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

    public bool IsEmpty => DayLoad.HasLoaded && !DayLoad.HasError && Rows.Count == 0;

    public bool HasRows => Rows.Count > 0;

    public AsyncCommand AddCommand { get; }

    public override async Task OnNavigatedToAsync() => await Task.WhenAll(Calendar.ReloadAsync(), ReloadDayAsync());

    public Task ReloadDayAsync() => DayLoad.RunAsync(async ct =>
    {
        var date = _selected;
        var page = await Api.Schedules.SearchAsync(new ScheduleSearch(From: date, To: date, PageSize: 100, Sort: "equipment", IncludeCancelled: IncludeCancelled), ct);
        ct.ThrowIfCancellationRequested();
        _totalCount = page.TotalCount;
        Rows = page.Items.Select(s => new AdminScheduleRow(s, Today, EditAsync, CancelAsync)).ToList();
        OnPropertiesChanged(nameof(CountText), nameof(IsEmpty));
    });

    private async Task EditAsync(Schedule? schedule)
    {
        var dialog = new ScheduleFormDialogViewModel(Session, schedule, _selected, Today);
        _ = dialog.LoadOptionsAsync();
        if (!await Session.ShowAsync(dialog) || dialog.Saved is not { } saved)
        {
            return;
        }

        Notice = NoticeViewModel.Info($"{Format.DateJa(saved.ScheduledDate)}の {saved.EquipmentCode} の予定を{(schedule is null ? "追加" : "変更")}しました。");
        _selected = saved.ScheduledDate;
        OnPropertyChanged(nameof(DayTitle));
        await Task.WhenAll(Calendar.ShowDateAsync(saved.ScheduledDate), ReloadDayAsync());
    }

    private async Task CancelAsync(Schedule schedule)
    {
        var dialog = new CancelScheduleDialogViewModel(Api, schedule);
        if (!await Session.ShowAsync(dialog))
        {
            return;
        }

        Notice = NoticeViewModel.Info($"{Format.DateJa(schedule.ScheduledDate)}の {schedule.EquipmentCode} の予定を取り消しました。");
        await Task.WhenAll(Calendar.ReloadAsync(), ReloadDayAsync());
    }
}

public sealed class AdminScheduleRow
{
    public AdminScheduleRow(Schedule s, DateOnly today, Func<Schedule, Task> edit, Func<Schedule, Task> cancel)
    {
        Schedule = s;
        Title = $"{s.EquipmentCode} {s.EquipmentName}";
        Sub = $"{s.FactorySiteName} {s.LocationName}・{s.TemplateName}（第{s.TemplateVersion}版）・担当 {s.AssignedOperatorName}";
        Notes = string.IsNullOrWhiteSpace(s.Notes) ? null : $"備考：{s.Notes}";
        IsEditable = !s.IsCancelled && s.InspectionStatus == InspectionStatus.NotStarted && s.ScheduledDate >= today;
        EditCommand = new AsyncCommand(() => edit(s));
        CancelCommand = new AsyncCommand(() => cancel(s));
    }

    public Schedule Schedule { get; }

    public EquipmentType EquipmentType => Schedule.EquipmentType;

    public string Title { get; }

    public string Sub { get; }

    public string? Notes { get; }

    public bool HasNotes => Notes is not null;

    public bool IsCancelled => Schedule.IsCancelled;

    public bool IsActive => !Schedule.IsCancelled;

    public double RowOpacity => IsCancelled ? 0.6 : 1;

    public InspectionStatus Status => Schedule.InspectionStatus;

    public bool IsEditable { get; }

    public AsyncCommand EditCommand { get; }

    public AsyncCommand CancelCommand { get; }
}

/// <summary>
/// 予定の作成・変更（WEB-ADM-011）。設備は稼働中のみ、点検票は設備種別に合う有効版のみ、担当は有効な点検担当者のみを選べる。
/// 最終的な検証（当日以降・重複・状態）はサーバーが行い、エラーはダイアログ内に出す。
/// </summary>
public sealed class ScheduleFormDialogViewModel : FormDialogViewModel
{
    private readonly Session _session;
    private readonly Schedule? _schedule;
    private IReadOnlyList<Equipment> _equipments = [];
    private IReadOnlyList<TemplateSummary> _templates = [];
    private DateTime? _date;
    private IReadOnlyList<Option> _equipmentOptions = [Option.Unselected];
    private IReadOnlyList<Option> _templateOptions = [Option.Unselected];
    private IReadOnlyList<Option> _inspectorOptions = [Option.Unselected];
    private Option? _equipment = Option.Unselected;
    private Option? _template = Option.Unselected;
    private Option? _inspector = Option.Unselected;
    private string _notes;
    private bool _optionsLoaded;

    public ScheduleFormDialogViewModel(Session session, Schedule? schedule, DateOnly defaultDate, DateOnly today)
        : base(schedule is null ? "予定を追加" : "予定を変更", schedule is null ? "予定を追加" : "変更を保存")
    {
        _session = session;
        _schedule = schedule;
        Today = today;
        _date = Dates.ToDateTime(schedule?.ScheduledDate ?? ScheduleForm.InitialDate(defaultDate, today));
        _notes = schedule?.Notes ?? string.Empty;
    }

    public Schedule? Saved { get; private set; }

    public DateOnly Today { get; }

    public DateTime MinDate => Today.ToDateTime(TimeOnly.MinValue);

    public DateTime? Date
    {
        get => _date;
        set => SetProperty(ref _date, value);
    }

    public IReadOnlyList<Option> EquipmentOptions
    {
        get => _equipmentOptions;
        private set => SetProperty(ref _equipmentOptions, value);
    }

    public Option? Equipment
    {
        get => _equipment;
        set
        {
            if (!SetProperty(ref _equipment, value) || value is null || !_optionsLoaded)
            {
                return;
            }

            var type = SelectedEquipmentType;
            var next = ScheduleForm.TemplateAfterEquipmentChange(_templates, _template?.AsGuid, type);
            RebuildTemplates(next?.ToString());
            OnPropertiesChanged(nameof(TemplateHint), nameof(HasEquipment), nameof(NoMatchingTemplate));
        }
    }

    public IReadOnlyList<Option> TemplateOptions
    {
        get => _templateOptions;
        private set => SetProperty(ref _templateOptions, value);
    }

    public Option? Template
    {
        get => _template;
        set => SetProperty(ref _template, value);
    }

    public IReadOnlyList<Option> InspectorOptions
    {
        get => _inspectorOptions;
        private set => SetProperty(ref _inspectorOptions, value);
    }

    public Option? Inspector
    {
        get => _inspector;
        set => SetProperty(ref _inspector, value);
    }

    public string Notes
    {
        get => _notes;
        set => SetProperty(ref _notes, value);
    }

    public bool HasEquipment => _equipment is { IsEmpty: false };

    public string TemplateHint => SelectedEquipmentType is { } t ? $"{Labels.EquipmentType(t)}の有効な点検票" : "先に設備を選んでください。";

    public bool NoMatchingTemplate => _optionsLoaded && SelectedEquipmentType is not null && TemplateOptions.Count <= 1;

    public string? ScheduledDateError => FieldError("scheduledDate");

    public string? EquipmentIdError => FieldError("equipmentId");

    public string? InspectionTemplateIdError => FieldError("inspectionTemplateId");

    public string? AssignedOperatorIdError => FieldError("assignedOperatorId");

    public string? NotesError => FieldError("notes");

    private EquipmentType? SelectedEquipmentType
    {
        get
        {
            var id = _equipment?.AsGuid;
            if (id is null)
            {
                return null;
            }

            return _equipments.FirstOrDefault(e => e.Id == id)?.EquipmentType
                   ?? (_schedule?.EquipmentId == id ? _schedule.EquipmentType : null);
        }
    }

    public async Task LoadOptionsAsync()
    {
        try
        {
            var equipments = _session.InServiceEquipmentOptionsAsync();
            var templates = _session.ActiveTemplateOptionsAsync();
            var inspectors = _session.InspectorOptionsAsync();
            _equipments = await equipments;
            _templates = await templates;
            var ops = await inspectors;

            var equipmentOptions = _equipments.Select(e => new Option(e.Id.ToString(), $"{e.EquipmentCode} {e.Name}（{e.FactorySiteName} {e.LocationName}）")).ToList();
            if (_schedule is { } s && _equipments.All(e => e.Id != s.EquipmentId))
            {
                equipmentOptions.Add(new Option(s.EquipmentId.ToString(), $"{s.EquipmentCode} {s.EquipmentName}（稼働中ではありません）"));
            }

            EquipmentOptions = Option.WithUnselected(equipmentOptions);
            _equipment = Option.Find(EquipmentOptions, _schedule?.EquipmentId.ToString()) ?? Option.Unselected;
            OnPropertyChanged(nameof(Equipment));

            InspectorOptions = Option.WithUnselected(ops.Select(o => new Option(o.Id.ToString(), $"{o.DisplayName}（{o.LoginId}）")));
            Inspector = Option.Find(InspectorOptions, _schedule?.AssignedOperatorId.ToString()) ?? Option.Unselected;

            _optionsLoaded = true;
            RebuildTemplates(_schedule?.InspectionTemplateId.ToString());
            OnPropertiesChanged(nameof(TemplateHint), nameof(HasEquipment), nameof(NoMatchingTemplate));
        }
        catch (Exception e)
        {
            ErrorMessage = ErrorMessages.For(e);
        }
    }

    protected override bool Validate()
    {
        if (Date is null || Equipment?.AsGuid is null || Template?.AsGuid is null || Inspector?.AsGuid is null)
        {
            ErrorMessage = "予定日・設備・点検票・担当者を選んでください。";
            return false;
        }

        return true;
    }

    protected override async Task SubmitCoreAsync()
    {
        var input = new ScheduleInput(
            DateOnly.FromDateTime(Date!.Value),
            Equipment!.AsGuid!.Value,
            Template!.AsGuid!.Value,
            Inspector!.AsGuid!.Value,
            Client.Domain.InspectionValues.NullIfBlank(Notes));
        Saved = _schedule is null
            ? await _session.Api.Schedules.CreateAsync(input)
            : await _session.Api.Schedules.UpdateAsync(_schedule.Id, input);
    }

    private void RebuildTemplates(string? selectKey)
    {
        var matching = ScheduleForm.TemplatesFor(_templates, SelectedEquipmentType);
        TemplateOptions = HasEquipment
            ? Option.WithUnselected(matching.Select(t => new Option(t.Id.ToString(), $"{t.Name}（{t.TemplateCode} 第{t.Version}版）")))
            : [Option.Unselected];
        Template = Option.Find(TemplateOptions, selectKey) ?? Option.Unselected;
    }
}

/// <summary>予定の取消（物理削除しない）。理由は任意で操作履歴に残る。</summary>
public sealed class CancelScheduleDialogViewModel : FormDialogViewModel
{
    private readonly ApiClient _api;
    private readonly Schedule _schedule;
    private string _reason = string.Empty;

    public CancelScheduleDialogViewModel(ApiClient api, Schedule schedule)
        : base("予定を取り消しますか？", "取り消す", danger: true)
    {
        _api = api;
        _schedule = schedule;
        Summary = $"{Format.DateJa(schedule.ScheduledDate)}・{schedule.EquipmentCode} {schedule.EquipmentName}（担当 {schedule.AssignedOperatorName}）。取り消した後は、同じ設備・同じ日に新しい予定を登録できます。";
    }

    public string Summary { get; }

    public string Reason
    {
        get => _reason;
        set => SetProperty(ref _reason, value);
    }

    public string? ReasonError => FieldError("reason");

    protected override Task SubmitCoreAsync() => _api.Schedules.CancelAsync(_schedule.Id, Client.Domain.InspectionValues.NullIfBlank(Reason));
}
