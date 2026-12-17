using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Controls;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.ViewModels.Admin;

/// <summary>設備台帳（ADM-208）。設備・設置場所・工場をタブで切り替える。</summary>
public sealed class EquipmentLedgerViewModel : PageViewModel
{
    private int _selectedTab;

    public EquipmentLedgerViewModel(Session session)
        : base(session)
    {
        Equipments = new EquipmentsTabViewModel(session);
        Locations = new LocationsTabViewModel(session);
        Sites = new SitesTabViewModel(session);
    }

    public override string NavKey => "equipments";

    public EquipmentsTabViewModel Equipments { get; }

    public LocationsTabViewModel Locations { get; }

    public SitesTabViewModel Sites { get; }

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
            {
                _ = ActivateAsync();
            }
        }
    }

    public override Task OnNavigatedToAsync() => ActivateAsync();

    private Task ActivateAsync() => SelectedTab switch
    {
        1 => Locations.ActivateAsync(),
        2 => Sites.ActivateAsync(),
        _ => Equipments.ActivateAsync(),
    };
}

/// <summary>マスタのタブの共通部分（検索・一覧・ページング・お知らせ）。</summary>
public abstract class MasterTabViewModel<TRow> : ObservableObject
{
    private readonly Debouncer _debounce = new(TimeSpan.FromMilliseconds(300));
    private IReadOnlyList<TRow> _rows = [];
    private string _query = string.Empty;
    private NoticeViewModel? _notice;

    protected MasterTabViewModel(Session session, int pageSize)
    {
        Session = session;
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(pageSize, ReloadAsync);
    }

    protected Session Session { get; }

    protected ApiClient Api => Session.Api;

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<TRow> Rows
    {
        get => _rows;
        protected set
        {
            if (SetProperty(ref _rows, value))
            {
                OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
            }
        }
    }

    public bool IsEmpty => Load.HasLoaded && !Load.HasError && Rows.Count == 0;

    public bool HasRows => Rows.Count > 0;

    /// <summary>コード・名称の検索（入力が止まってから検索する）。</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value))
            {
                _debounce.Run(FilterChanged);
            }
        }
    }

    public NoticeViewModel? Notice
    {
        get => _notice;
        set => SetProperty(ref _notice, value);
    }

    public virtual async Task ActivateAsync()
    {
        if (!Load.HasLoaded)
        {
            await LoadOptionsAsync();
            await ReloadAsync();
        }
    }

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        await LoadPageAsync(ct);
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });

    protected virtual Task LoadOptionsAsync() => Task.CompletedTask;

    protected abstract Task LoadPageAsync(CancellationToken ct);

    protected void FilterChanged()
    {
        Pager.Reset();
        _ = ReloadAsync();
    }

    protected string? QueryOrNull => string.IsNullOrWhiteSpace(Query) ? null : Query.Trim();

    /// <summary>マスタを変更したあと：お知らせを出し、一覧と選択肢を取り直す。</summary>
    protected async Task SavedAsync(string message)
    {
        Notice = NoticeViewModel.Info(message);
        Session.InvalidateOptions();
        await ReloadAsync();
    }
}

// ---------------- 工場 ----------------

/// <summary>工場（WEB-ADM-009）</summary>
public sealed class SitesTabViewModel : MasterTabViewModel<SiteRow>
{
    private bool _includeInactive = true;

    public SitesTabViewModel(Session session)
        : base(session, 20)
    {
        AddCommand = new AsyncCommand(() => EditAsync(null));
    }

    public bool IncludeInactive
    {
        get => _includeInactive;
        set
        {
            if (SetProperty(ref _includeInactive, value))
            {
                FilterChanged();
            }
        }
    }

    public AsyncCommand AddCommand { get; }

    protected override async Task LoadPageAsync(CancellationToken ct)
    {
        var page = await Api.Sites.SearchAsync(new ListQuery(Pager.Page, Pager.PageSize, Q: QueryOrNull), IncludeInactive, ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(s => new SiteRow(s, EditAsync, ToggleAsync)).ToList();
    }

    private async Task EditAsync(FactorySite? site)
    {
        var dialog = new SiteDialogViewModel(Api, site);
        if (await Session.ShowAsync(dialog) && dialog.Saved is { } saved)
        {
            await SavedAsync($"{saved.Name}を保存しました。");
        }
    }

    private async Task ToggleAsync(FactorySite site)
    {
        try
        {
            var s = await Api.Sites.SetActiveAsync(site.Id, !site.IsActive);
            await SavedAsync($"{s.Name}を{(s.IsActive ? "有効" : "無効")}にしました。");
        }
        catch (Exception e)
        {
            Notice = NoticeViewModel.Error(e);
        }
    }
}

public sealed class SiteRow(FactorySite s, Func<FactorySite, Task> edit, Func<FactorySite, Task> toggle)
{
    public string Code { get; } = s.Code;
    public string Name { get; } = s.Name;
    public string? Description { get; } = s.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool IsActive { get; } = s.IsActive;
    public string ActiveText => IsActive ? "✓ 有効" : "－ 無効";
    public ChipTone ActiveTone => IsActive ? ChipTone.Safe : ChipTone.Neutral;
    public string ToggleText => IsActive ? "無効にする" : "有効にする";
    public AsyncCommand EditCommand { get; } = new(() => edit(s));
    public AsyncCommand ToggleCommand { get; } = new(() => toggle(s));
}

public sealed class SiteDialogViewModel : FormDialogViewModel
{
    private readonly ApiClient _api;
    private readonly FactorySite? _site;
    private string _code;
    private string _name;
    private string _description;

    public SiteDialogViewModel(ApiClient api, FactorySite? site)
        : base(site is null ? "工場を追加" : "工場を編集", "保存")
    {
        _api = api;
        _site = site;
        _code = site?.Code ?? string.Empty;
        _name = site?.Name ?? string.Empty;
        _description = site?.Description ?? string.Empty;
    }

    public FactorySite? Saved { get; private set; }

    public bool IsNew => _site is null;

    public bool IsCodeReadOnly => _site is not null;

    public string CodeHint => _site is null ? "英数字・記号。保存時に大文字になります（20文字まで）。" : "コードは変更できません。";

    public string Code
    {
        get => _code;
        set => SetProperty(ref _code, value);
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public string? CodeError => FieldError("code");

    public string? NameError => FieldError("name");

    public string? DescriptionError => FieldError("description");

    protected override async Task SubmitCoreAsync()
    {
        var description = InspectionValues.NullIfBlank(Description);
        Saved = _site is null
            ? await _api.Sites.CreateAsync(Code, Name, description)
            : await _api.Sites.UpdateAsync(_site.Id, Name, description);
    }
}

// ---------------- 設置場所 ----------------

/// <summary>設置場所（WEB-ADM-009）</summary>
public sealed class LocationsTabViewModel : MasterTabViewModel<LocationRow>
{
    private bool _includeInactive = true;
    private IReadOnlyList<Option> _siteOptions = [Option.All];
    private Option? _site = Option.All;

    public LocationsTabViewModel(Session session)
        : base(session, 20)
    {
        AddCommand = new AsyncCommand(() => EditAsync(null));
    }

    public bool IncludeInactive
    {
        get => _includeInactive;
        set
        {
            if (SetProperty(ref _includeInactive, value))
            {
                FilterChanged();
            }
        }
    }

    public IReadOnlyList<Option> SiteOptions
    {
        get => _siteOptions;
        private set => SetProperty(ref _siteOptions, value);
    }

    public Option? Site
    {
        get => _site;
        set
        {
            if (SetProperty(ref _site, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public AsyncCommand AddCommand { get; }

    protected override async Task LoadOptionsAsync()
    {
        try
        {
            var sites = await Session.SiteOptionsAsync(includeInactive: true);
            SiteOptions = Option.WithAll(sites.Select(s => new Option(s.Id.ToString(), s.Name)));
            _site = Option.All;
            OnPropertyChanged(nameof(Site));
        }
        catch (ApiError)
        {
        }
    }

    protected override async Task LoadPageAsync(CancellationToken ct)
    {
        var page = await Api.Locations.SearchAsync(new ListQuery(Pager.Page, Pager.PageSize, Q: QueryOrNull), Site?.AsGuid, IncludeInactive, ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(l => new LocationRow(l, EditAsync, ToggleAsync)).ToList();
    }

    private async Task EditAsync(Location? location)
    {
        var dialog = new LocationDialogViewModel(Session, location, Site?.AsGuid);
        _ = dialog.LoadOptionsAsync();
        if (await Session.ShowAsync(dialog) && dialog.Saved is { } saved)
        {
            await SavedAsync($"{saved.Name}を保存しました。");
        }
    }

    private async Task ToggleAsync(Location location)
    {
        try
        {
            var l = await Api.Locations.SetActiveAsync(location.Id, !location.IsActive);
            await SavedAsync($"{l.Name}を{(l.IsActive ? "有効" : "無効")}にしました。");
        }
        catch (Exception e)
        {
            Notice = NoticeViewModel.Error(e);
        }
    }
}

public sealed class LocationRow(Location l, Func<Location, Task> edit, Func<Location, Task> toggle)
{
    public string Code { get; } = l.Code;
    public string Name { get; } = l.Name;
    public string? Floor { get; } = l.Floor;
    public bool HasFloor => !string.IsNullOrWhiteSpace(Floor);
    public string Sub { get; } = $"{l.FactorySiteName}（{l.FactorySiteCode}）" + (string.IsNullOrWhiteSpace(l.Description) ? string.Empty : $"・{l.Description}");
    public bool IsActive { get; } = l.IsActive;
    public string ActiveText => IsActive ? "✓ 有効" : "－ 無効";
    public ChipTone ActiveTone => IsActive ? ChipTone.Safe : ChipTone.Neutral;
    public string ToggleText => IsActive ? "無効にする" : "有効にする";
    public AsyncCommand EditCommand { get; } = new(() => edit(l));
    public AsyncCommand ToggleCommand { get; } = new(() => toggle(l));
}

public sealed class LocationDialogViewModel : FormDialogViewModel
{
    private readonly Session _session;
    private readonly Location? _location;
    private IReadOnlyList<Option> _siteOptions = [Option.Unselected];
    private Option? _site = Option.Unselected;
    private readonly Guid? _defaultSiteId;
    private string _code;
    private string _name;
    private string _floor;
    private string _description;

    public LocationDialogViewModel(Session session, Location? location, Guid? defaultSiteId)
        : base(location is null ? "設置場所を追加" : "設置場所を編集", "保存")
    {
        _session = session;
        _location = location;
        _defaultSiteId = defaultSiteId;
        _code = location?.Code ?? string.Empty;
        _name = location?.Name ?? string.Empty;
        _floor = location?.Floor ?? string.Empty;
        _description = location?.Description ?? string.Empty;
    }

    public Location? Saved { get; private set; }

    public bool IsNew => _location is null;

    public bool IsExisting => _location is not null;

    public string SiteText => _location is null ? string.Empty : $"{_location.FactorySiteName}（{_location.FactorySiteCode}）";

    public string SiteHint => _location is null ? "有効な工場だけを表示しています。" : "所属する工場は変更できません。";

    public string CodeHint => _location is null ? "工場内で重複しないコード（30文字まで）。" : "コードは変更できません。";

    public IReadOnlyList<Option> SiteOptions
    {
        get => _siteOptions;
        private set => SetProperty(ref _siteOptions, value);
    }

    public Option? Site
    {
        get => _site;
        set => SetProperty(ref _site, value);
    }

    public string Code
    {
        get => _code;
        set => SetProperty(ref _code, value);
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Floor
    {
        get => _floor;
        set => SetProperty(ref _floor, value);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public string? FactorySiteIdError => FieldError("factorySiteId");

    public string? CodeError => FieldError("code");

    public string? NameError => FieldError("name");

    public string? FloorError => FieldError("floor");

    public string? DescriptionError => FieldError("description");

    public async Task LoadOptionsAsync()
    {
        if (_location is not null)
        {
            return;
        }

        try
        {
            var sites = await _session.SiteOptionsAsync(includeInactive: false);
            SiteOptions = Option.WithUnselected(sites.Select(s => new Option(s.Id.ToString(), $"{s.Name}（{s.Code}）")));
            Site = Option.Find(SiteOptions, _defaultSiteId?.ToString()) ?? Option.Unselected;
        }
        catch (Exception e)
        {
            ErrorMessage = ErrorMessages.For(e);
        }
    }

    protected override bool Validate()
    {
        if (_location is null && Site?.AsGuid is null)
        {
            ErrorMessage = "工場を選んでください。";
            return false;
        }

        return true;
    }

    protected override async Task SubmitCoreAsync()
    {
        var floor = InspectionValues.NullIfBlank(Floor);
        var description = InspectionValues.NullIfBlank(Description);
        Saved = _location is null
            ? await _session.Api.Locations.CreateAsync(Site!.AsGuid!.Value, Code, Name, floor, description)
            : await _session.Api.Locations.UpdateAsync(_location.Id, Name, floor, description);
    }
}

// ---------------- 設備 ----------------

/// <summary>設備台帳（ADM-208 / WEB-ADM-009）</summary>
public sealed class EquipmentsTabViewModel : MasterTabViewModel<EquipmentRow>
{
    private IReadOnlyList<Option> _siteOptions = [Option.All];
    private Option? _site = Option.All;
    private Option? _type = Option.All;
    private Option? _status = Option.All;

    public EquipmentsTabViewModel(Session session)
        : base(session, 20)
    {
        TypeOptions = Option.WithAll(Labels.EquipmentTypes.Select(t => new Option(t.ToString(), Labels.EquipmentType(t))));
        StatusOptions = Option.WithAll(Labels.EquipmentStatuses.Select(s => new Option(s.ToString(), Labels.EquipmentStatus(s))));
        AddCommand = new AsyncCommand(() => EditAsync(null));
    }

    public IReadOnlyList<Option> SiteOptions
    {
        get => _siteOptions;
        private set => SetProperty(ref _siteOptions, value);
    }

    public Option? Site
    {
        get => _site;
        set
        {
            if (SetProperty(ref _site, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public IReadOnlyList<Option> TypeOptions { get; }

    public Option? Type
    {
        get => _type;
        set
        {
            if (SetProperty(ref _type, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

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

    public AsyncCommand AddCommand { get; }

    protected override async Task LoadOptionsAsync()
    {
        try
        {
            var sites = await Session.SiteOptionsAsync(includeInactive: true);
            SiteOptions = Option.WithAll(sites.Select(s => new Option(s.Id.ToString(), s.Name)));
            _site = Option.All;
            OnPropertyChanged(nameof(Site));
        }
        catch (ApiError)
        {
        }
    }

    protected override async Task LoadPageAsync(CancellationToken ct)
    {
        var page = await Api.Equipments.SearchAsync(
            new ListQuery(Pager.Page, Pager.PageSize, "location", QueryOrNull),
            Site?.AsGuid,
            equipmentType: Type?.AsEnum<EquipmentType>(),
            status: Status?.AsEnum<EquipmentStatus>(),
            ct: ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(e => new EquipmentRow(e, EditAsync)).ToList();
    }

    private async Task EditAsync(Equipment? equipment)
    {
        var dialog = new EquipmentDialogViewModel(Session, equipment);
        _ = dialog.LoadOptionsAsync();
        if (await Session.ShowAsync(dialog) && dialog.Saved is { } saved)
        {
            await SavedAsync($"{saved.EquipmentCode} {saved.Name}を保存しました。");
        }
    }
}

public sealed class EquipmentRow(Equipment e, Func<Equipment, Task> edit)
{
    public EquipmentType EquipmentType { get; } = e.EquipmentType;
    public string Code { get; } = e.EquipmentCode;
    public string Name { get; } = e.Name;
    public string TypeLabel { get; } = Labels.EquipmentType(e.EquipmentType);
    public string Sub { get; } = $"{e.FactorySiteName} {e.LocationName}"
                                 + (string.IsNullOrWhiteSpace(e.Manufacturer) ? string.Empty : $"・{e.Manufacturer}")
                                 + (string.IsNullOrWhiteSpace(e.ModelNumber) ? string.Empty : $" {e.ModelNumber}")
                                 + (e.InstalledOn is { } d ? $"・設置 {Format.FullDateJa(d)}" : string.Empty);
    public string StatusText { get; } = Labels.EquipmentStatus(e.Status);
    public ChipTone StatusTone { get; } = e.Status switch
    {
        EquipmentStatus.InService => ChipTone.Safe,
        EquipmentStatus.UnderMaintenance => ChipTone.Caution,
        _ => ChipTone.Neutral,
    };
    public AsyncCommand EditCommand { get; } = new(() => edit(e));
}

public sealed class EquipmentDialogViewModel : FormDialogViewModel
{
    private readonly Session _session;
    private readonly Equipment? _equipment;
    private IReadOnlyList<Option> _locationOptions = [Option.Unselected];
    private Option? _location = Option.Unselected;
    private Option? _type;
    private Option? _status;
    private string _code;
    private string _name;
    private string _manufacturer;
    private string _modelNumber;
    private string _serialNumber;
    private DateTime? _installedOn;
    private string _notes;

    public EquipmentDialogViewModel(Session session, Equipment? equipment)
        : base(equipment is null ? "設備を追加" : "設備を編集", "保存")
    {
        _session = session;
        _equipment = equipment;
        IsWide = true;
        TypeOptions = Option.WithUnselected(Labels.EquipmentTypes.Select(t => new Option(t.ToString(), Labels.EquipmentType(t))));
        StatusOptions = Labels.EquipmentStatuses.Select(s => new Option(s.ToString(), Labels.EquipmentStatus(s))).ToList();
        _type = Option.Find(TypeOptions, equipment?.EquipmentType.ToString()) ?? Option.Unselected;
        _status = Option.Find(StatusOptions, (equipment?.Status ?? EquipmentStatus.InService).ToString());
        _code = equipment?.EquipmentCode ?? string.Empty;
        _name = equipment?.Name ?? string.Empty;
        _manufacturer = equipment?.Manufacturer ?? string.Empty;
        _modelNumber = equipment?.ModelNumber ?? string.Empty;
        _serialNumber = equipment?.SerialNumber ?? string.Empty;
        _installedOn = Dates.ToDateTime(equipment?.InstalledOn);
        _notes = equipment?.Notes ?? string.Empty;
    }

    public Equipment? Saved { get; private set; }

    public bool IsNew => _equipment is null;

    public bool IsExisting => _equipment is not null;

    public bool IsRetired => _equipment?.Status == EquipmentStatus.Retired;

    public bool CanChangeStatus => !IsRetired;

    public string CodeHint => IsNew ? "銘板のコード（30文字まで、大文字で保存）。" : "コードは変更できません。";

    public string? TypeHint => IsNew ? null : "種別は変更できません（点検票の適合のため）。";

    public string StatusHint => IsRetired ? "廃止した設備は状態を戻せません。" : "稼働中以外の設備には新しい予定を登録できません。廃止は元に戻せません。";

    public IReadOnlyList<Option> TypeOptions { get; }

    public IReadOnlyList<Option> StatusOptions { get; }

    public IReadOnlyList<Option> LocationOptions
    {
        get => _locationOptions;
        private set => SetProperty(ref _locationOptions, value);
    }

    public Option? Location
    {
        get => _location;
        set => SetProperty(ref _location, value);
    }

    public Option? Type
    {
        get => _type;
        set => SetProperty(ref _type, value);
    }

    public Option? Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public string Code
    {
        get => _code;
        set => SetProperty(ref _code, value);
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Manufacturer
    {
        get => _manufacturer;
        set => SetProperty(ref _manufacturer, value);
    }

    public string ModelNumber
    {
        get => _modelNumber;
        set => SetProperty(ref _modelNumber, value);
    }

    public string SerialNumber
    {
        get => _serialNumber;
        set => SetProperty(ref _serialNumber, value);
    }

    public DateTime? InstalledOn
    {
        get => _installedOn;
        set => SetProperty(ref _installedOn, value);
    }

    public string Notes
    {
        get => _notes;
        set => SetProperty(ref _notes, value);
    }

    public string? EquipmentCodeError => FieldError("equipmentCode");

    public string? EquipmentTypeError => FieldError("equipmentType");

    public string? NameError => FieldError("name");

    public string? LocationIdError => FieldError("locationId");

    public string? StatusError => FieldError("status");

    public string? InstalledOnError => FieldError("installedOn");

    public async Task LoadOptionsAsync()
    {
        try
        {
            var locations = await _session.ActiveLocationOptionsAsync();
            var options = locations.Select(l => new Option(l.Id.ToString(), $"{l.FactorySiteName} {l.Name}（{l.Code}）")).ToList();
            if (_equipment is { } e && locations.All(l => l.Id != e.LocationId))
            {
                options.Add(new Option(e.LocationId.ToString(), $"{e.FactorySiteName} {e.LocationName}（無効）"));
            }

            LocationOptions = Option.WithUnselected(options);
            Location = Option.Find(LocationOptions, _equipment?.LocationId.ToString()) ?? Option.Unselected;
        }
        catch (Exception e)
        {
            ErrorMessage = ErrorMessages.For(e);
        }
    }

    protected override bool Validate()
    {
        if (Location?.AsGuid is null || (IsNew && Type?.AsEnum<EquipmentType>() is null))
        {
            ErrorMessage = "設置場所と設備種別を選んでください。";
            return false;
        }

        return true;
    }

    protected override async Task SubmitCoreAsync()
    {
        var locationId = Location!.AsGuid!.Value;
        var installedOn = Dates.ToDateOnly(InstalledOn);
        Saved = _equipment is null
            ? await _session.Api.Equipments.CreateAsync(new EquipmentCreate(
                locationId, Code, Name, Type!.AsEnum<EquipmentType>()!.Value,
                InspectionValues.NullIfBlank(Manufacturer), InspectionValues.NullIfBlank(ModelNumber), InspectionValues.NullIfBlank(SerialNumber),
                installedOn, InspectionValues.NullIfBlank(Notes)))
            : await _session.Api.Equipments.UpdateAsync(_equipment.Id, new EquipmentUpdate(
                locationId, Name,
                InspectionValues.NullIfBlank(Manufacturer), InspectionValues.NullIfBlank(ModelNumber), InspectionValues.NullIfBlank(SerialNumber),
                installedOn, InspectionValues.NullIfBlank(Notes), Status?.AsEnum<EquipmentStatus>() ?? _equipment.Status));
    }
}
