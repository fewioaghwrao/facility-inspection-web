using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;

namespace FacilityInspection.Desktop.ViewModels.Member;

/// <summary>担当点検一覧（MEM-102 / WEB-MEM-003）。状態と期間で絞り込む。</summary>
public sealed class MemberInspectionsViewModel : PageViewModel
{
    private Option? _status = Option.All;
    private DateTime? _from;
    private DateTime? _to;
    private IReadOnlyList<InspectionRowViewModel> _rows = [];

    public MemberInspectionsViewModel(Session session)
        : base(session)
    {
        StatusOptions = Option.WithAll(Labels.InspectionStatuses.Select(s => new Option(s.ToString(), Labels.Status(s).Label)));
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(5, ReloadAsync);
    }

    public override string NavKey => "member-inspections";

    public IReadOnlyList<Option> StatusOptions { get; }

    public Option? Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                FilterChanged();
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
                FilterChanged();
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
                FilterChanged();
            }
        }
    }

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<InspectionRowViewModel> Rows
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

    public override Task OnNavigatedToAsync() => ReloadAsync();

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var page = await Api.Inspections.SearchAsync(
            new InspectionSearch(
                Status: Status?.AsEnum<InspectionStatus>(),
                From: Dates.ToDateOnly(From),
                To: Dates.ToDateOnly(To),
                Page: Pager.Page,
                PageSize: Pager.PageSize,
                Sort: "dateDesc"),
            ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(i => new InspectionRowViewModel(i, InspectionRowStyle.Member, OpenAsync)).ToList();
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });

    private void FilterChanged()
    {
        Pager.Reset();
        _ = ReloadAsync();
    }

    private Task OpenAsync(InspectionListItem item)
        => item.InspectionId is { } id
            ? Session.NavigateAsync(new InspectionEntryViewModel(Session, id))
            : Session.NavigateAsync(new MemberHomeViewModel(Session, item.ScheduledDate));
}

public enum InspectionRowStyle { Member, Default, Completed, Assignee }

/// <summary>点検一覧の行（担当点検一覧・実施状況・承認待ち・未実施で共通）。</summary>
public sealed class InspectionRowViewModel
{
    public InspectionRowViewModel(InspectionListItem item, InspectionRowStyle style, Func<InspectionListItem, Task>? open)
    {
        Item = item;
        DateText = Format.DateJa(item.ScheduledDate);
        if (style == InspectionRowStyle.Member)
        {
            Sub1 = $"{item.LocationName}・{item.TemplateName}" + (item.CompletedAtUtc is { } c ? $"・完了 {Format.DateTimeJa(c)}" : string.Empty);
            Sub2 = null;
        }
        else
        {
            Sub1 = $"{item.FactorySiteName} {item.LocationName}・{item.TemplateName}（第{item.TemplateVersion}版）";
            Sub2 = $"担当 {item.AssignedOperatorName}"
                   + (style == InspectionRowStyle.Completed && item.CompletedAtUtc is { } done ? $"・完了 {Format.DateTimeJa(done)}" : string.Empty)
                   + (style == InspectionRowStyle.Default && item.ReviewedAtUtc is { } reviewed ? $"・確認 {Format.DateTimeJa(reviewed)}" : string.Empty);
        }

        AbnormalText = item.AbnormalCount > 0 ? $"▲ 異常 {item.AbnormalCount}" : null;
        CanOpen = open is not null;
        OpenCommand = new AsyncCommand(() => open?.Invoke(item) ?? Task.CompletedTask, () => CanOpen);
    }

    public InspectionListItem Item { get; }

    public string DateText { get; }

    public string Sub1 { get; }

    public string? Sub2 { get; }

    public bool HasSub2 => Sub2 is not null;

    public string? AbnormalText { get; }

    public bool HasAbnormal => AbnormalText is not null;

    public bool CanOpen { get; }

    public AsyncCommand OpenCommand { get; }
}

/// <summary>CalendarDatePicker（DateTime?）と業務日（DateOnly）の変換。</summary>
public static class Dates
{
    public static DateOnly? ToDateOnly(DateTime? value) => value is { } v ? DateOnly.FromDateTime(v) : null;

    public static DateTime? ToDateTime(DateOnly? value) => value?.ToDateTime(TimeOnly.MinValue);
}
