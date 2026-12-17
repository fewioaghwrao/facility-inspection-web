using System.Collections.ObjectModel;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Controls;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.ViewModels.Admin;

/// <summary>点検票の版の状態：下書き／使用中（公開・有効）／公開済み（未使用）</summary>
public static class TemplateState
{
    public static (string Text, ChipTone Tone) Of(bool isPublished, bool isActive)
        => !isPublished ? ("✎ 下書き", ChipTone.Caution) : isActive ? ("✓ 使用中", ChipTone.Safe) : ("公開済み（未使用）", ChipTone.Neutral);
}

/// <summary>点検票テンプレート管理（ADM-209 / WEB-ADM-010）</summary>
public sealed class TemplatesViewModel : PageViewModel
{
    private readonly Debouncer _debounce = new(TimeSpan.FromMilliseconds(300));
    private Option? _type = Option.All;
    private string _query = string.Empty;
    private bool _latestOnly = true;
    private IReadOnlyList<TemplateRowSummary> _rows = [];

    public TemplatesViewModel(Session session)
        : base(session)
    {
        TypeOptions = Option.WithAll(Labels.EquipmentTypes.Select(t => new Option(t.ToString(), Labels.EquipmentType(t))));
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(20, ReloadAsync);
        CreateCommand = new AsyncCommand(CreateAsync);
    }

    public override string NavKey => "templates";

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

    public bool LatestOnly
    {
        get => _latestOnly;
        set
        {
            if (SetProperty(ref _latestOnly, value))
            {
                FilterChanged();
            }
        }
    }

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<TemplateRowSummary> Rows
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

    public AsyncCommand CreateCommand { get; }

    public override Task OnNavigatedToAsync() => ReloadAsync();

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var page = await Api.Templates.SearchAsync(
            new ListQuery(Pager.Page, Pager.PageSize, Q: string.IsNullOrWhiteSpace(Query) ? null : Query.Trim()),
            equipmentType: Type?.AsEnum<EquipmentType>(),
            latestOnly: LatestOnly,
            ct: ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(t => new TemplateRowSummary(t, () => Session.NavigateAsync(new TemplateEditorViewModel(Session, t.Id)))).ToList();
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });

    private void FilterChanged()
    {
        Pager.Reset();
        _ = ReloadAsync();
    }

    private async Task CreateAsync()
    {
        var dialog = new CreateTemplateDialogViewModel(Api);
        if (await Session.ShowAsync(dialog) && dialog.Created is { } created)
        {
            Session.InvalidateOptions();
            await Session.NavigateAsync(new TemplateEditorViewModel(Session, created.Id));
        }
    }
}

public sealed class TemplateRowSummary
{
    public TemplateRowSummary(TemplateSummary t, Func<Task> open)
    {
        EquipmentType = t.EquipmentType;
        Name = t.Name;
        VersionText = $"第{t.Version}版";
        Sub = $"{t.TemplateCode}・{Labels.EquipmentType(t.EquipmentType)}・{t.ItemCount}項目" + (t.PublishedAtUtc is { } p ? $"・公開 {Format.DateTimeJa(p)}" : string.Empty);
        (StateText, StateTone) = TemplateState.Of(t.IsPublished, t.IsActive);
        OpenCommand = new AsyncCommand(open);
    }

    public EquipmentType EquipmentType { get; }
    public string Name { get; }
    public string VersionText { get; }
    public string Sub { get; }
    public string StateText { get; }
    public ChipTone StateTone { get; }
    public AsyncCommand OpenCommand { get; }
}

public sealed class CreateTemplateDialogViewModel : FormDialogViewModel
{
    private readonly ApiClient _api;
    private string _code = string.Empty;
    private string _name = string.Empty;
    private Option? _type = Option.Unselected;

    public CreateTemplateDialogViewModel(ApiClient api)
        : base("点検票を作成", "作成して項目を入力")
    {
        _api = api;
        TypeOptions = Option.WithUnselected(Labels.EquipmentTypes.Select(t => new Option(t.ToString(), Labels.EquipmentType(t))));
    }

    public TemplateDetail? Created { get; private set; }

    public IReadOnlyList<Option> TypeOptions { get; }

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

    public Option? Type
    {
        get => _type;
        set => SetProperty(ref _type, value);
    }

    public string? TemplateCodeError => FieldError("templateCode");

    public string? NameError => FieldError("name");

    public string? EquipmentTypeError => FieldError("equipmentType");

    protected override bool Validate()
    {
        if (Type?.AsEnum<EquipmentType>() is null)
        {
            ErrorMessage = "設備種別を選んでください。";
            return false;
        }

        return true;
    }

    protected override async Task SubmitCoreAsync()
        => Created = await _api.Templates.CreateAsync(Code, Name, Type!.AsEnum<EquipmentType>()!.Value, []);
}

/// <summary>点検票の編集（下書き）と、公開済み版の閲覧・新版作成・有効切替（WEB-ADM-010 / 詳細設計書 6.8）</summary>
public sealed class TemplateEditorViewModel : PageViewModel
{
    private readonly Guid _templateId;
    private TemplateDetail? _template;
    private string _name = string.Empty;
    private IReadOnlyList<TemplateVersionRow> _versions = [];

    public TemplateEditorViewModel(Session session, Guid templateId)
        : base(session)
    {
        _templateId = templateId;
        Load = new LoadState(ReloadAsync);
        InputTypeOptions = Labels.InputTypes.Select(t => new Option(t.ToString(), Labels.InputType(t))).ToList();
        BackCommand = new AsyncCommand(() => Session.NavigateAsync(new TemplatesViewModel(Session)));
        AddRowCommand = new RelayCommand(() =>
        {
            Rows.Add(new TemplateRowEditor(this, TemplateRow.Empty(Guid.NewGuid().ToString())));
            RowsChanged();
        });
        SaveCommand = new AsyncCommand(SaveAsync, () => IsIdle && IsDirty);
        PublishCommand = new AsyncCommand(PublishAsync, () => IsIdle && !IsDirty && Rows.Any(r => r.IsActive));
        DeleteCommand = new AsyncCommand(DeleteAsync, () => IsIdle);
        NextVersionCommand = new AsyncCommand(NextVersionAsync, () => IsIdle);
        ActivateCommand = new AsyncCommand(() => SetActiveAsync(true), () => IsIdle);
        DeactivateCommand = new AsyncCommand(() => SetActiveAsync(false), () => IsIdle);
    }

    public override string NavKey => "templates";

    public LoadState Load { get; }

    public IReadOnlyList<Option> InputTypeOptions { get; }

    public TemplateDetail? Template
    {
        get => _template;
        private set => SetProperty(ref _template, value);
    }

    public bool HasTemplate => Template is not null;

    public bool IsDraft => Template is { IsPublished: false };

    public bool IsPublished => Template is { IsPublished: true };

    public bool IsActiveVersion => Template is { IsActive: true };

    public bool IsInactiveVersion => Template is { IsPublished: true, IsActive: false };

    public EquipmentType EquipmentType => Template?.EquipmentType ?? EquipmentType.Other;

    public string Heading => Template is { } t ? $"{t.Name} 第{t.Version}版" : string.Empty;

    public string Sub => Template is { } t
        ? $"{t.TemplateCode}・{Labels.EquipmentType(t.EquipmentType)}" + (t.PublishedAtUtc is { } p ? $"・公開 {Format.DateTimeJa(p)}" : string.Empty)
        : string.Empty;

    public string StateText => Template is { } t ? TemplateState.Of(t.IsPublished, t.IsActive).Text : string.Empty;

    public ChipTone StateTone => Template is { } t ? TemplateState.Of(t.IsPublished, t.IsActive).Tone : ChipTone.Neutral;

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                RowsChanged();
            }
        }
    }

    public ObservableCollection<TemplateRowEditor> Rows { get; } = [];

    public string RowsCountText => $"{Rows.Count}件";

    public bool HasNoRows => Rows.Count == 0;

    /// <summary>公開済み版の項目（閲覧用）。</summary>
    public IReadOnlyList<PublishedItemRow> PublishedItems { get; private set; } = [];

    public IReadOnlyList<TemplateVersionRow> Versions
    {
        get => _versions;
        private set => SetProperty(ref _versions, value);
    }

    public bool IsDirty => Template is { IsPublished: false } t && (Name != t.Name || !Rows.Select(r => r.Row).SequenceEqual(TemplateRows.ToRows(t)));

    public override bool HasUnsavedChanges => IsDirty;

    public string SaveStateText => IsDirty ? "未保存の変更があります" : "保存済み";

    public string PublishHint => IsDirty ? "先に下書きを保存してください。" : Rows.Any(r => r.IsActive) ? string.Empty : "有効な項目が1つ以上必要です。";

    public AsyncCommand BackCommand { get; }

    public RelayCommand AddRowCommand { get; }

    public AsyncCommand SaveCommand { get; }

    public AsyncCommand PublishCommand { get; }

    public AsyncCommand DeleteCommand { get; }

    public AsyncCommand NextVersionCommand { get; }

    public AsyncCommand ActivateCommand { get; }

    public AsyncCommand DeactivateCommand { get; }

    public override Task OnNavigatedToAsync() => ReloadAsync();

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var t = await Api.Templates.GetAsync(_templateId, ct);
        ct.ThrowIfCancellationRequested();
        Apply(t);
        var versions = await Api.Templates.SearchAsync(new ListQuery(PageSize: 50, Sort: "code"), templateCode: t.TemplateCode, ct: ct);
        ct.ThrowIfCancellationRequested();
        Versions = versions.Items.Select(v => new TemplateVersionRow(v, v.Id == t.Id, () => Session.NavigateAsync(new TemplateEditorViewModel(Session, v.Id)))).ToList();
    });

    internal void RowsChanged()
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            Rows[i].SetPosition(i, Rows.Count);
        }

        OnPropertiesChanged(nameof(IsDirty), nameof(SaveStateText), nameof(PublishHint), nameof(RowsCountText), nameof(HasNoRows));
        SaveCommand.NotifyCanExecuteChanged();
        PublishCommand.NotifyCanExecuteChanged();
    }

    internal void Move(TemplateRowEditor row, int delta)
    {
        var index = Rows.IndexOf(row);
        var to = index + delta;
        if (index < 0 || to < 0 || to >= Rows.Count)
        {
            return;
        }

        Rows.Move(index, to);
        RowsChanged();
    }

    internal void Remove(TemplateRowEditor row)
    {
        Rows.Remove(row);
        RowsChanged();
    }

    protected override void OnBusyChanged()
    {
        foreach (var c in new[] { SaveCommand, PublishCommand, DeleteCommand, NextVersionCommand, ActivateCommand, DeactivateCommand })
        {
            c.NotifyCanExecuteChanged();
        }
    }

    private void Apply(TemplateDetail t)
    {
        Template = t;
        _name = t.Name;
        Rows.Clear();
        foreach (var r in TemplateRows.ToRows(t))
        {
            Rows.Add(new TemplateRowEditor(this, r));
        }

        PublishedItems = t.Items.Select(i => new PublishedItemRow(i)).ToList();
        OnPropertiesChanged(
            nameof(HasTemplate), nameof(IsDraft), nameof(IsPublished), nameof(IsActiveVersion), nameof(IsInactiveVersion), nameof(EquipmentType),
            nameof(Heading), nameof(Sub), nameof(StateText), nameof(StateTone), nameof(Name), nameof(PublishedItems));
        RowsChanged();
    }

    private async Task RefreshAfterAsync(string text)
    {
        Session.InvalidateOptions();
        await ReloadAsync();
        Notice = NoticeViewModel.Info(text);
    }

    private Task SaveAsync() => RunBusyAsync(async () =>
    {
        var built = TemplateRows.Build(Rows.Select(r => r.Row).ToList());
        foreach (var r in Rows)
        {
            r.Error = built.Errors.TryGetValue(r.Row.Key, out var message) ? message : null;
        }

        if (!built.Ok)
        {
            Notice = NoticeViewModel.Error("入力内容に誤りがあります。赤く表示された項目を確認してください。");
            return;
        }

        await Api.Templates.UpdateDraftAsync(_templateId, Name, built.Items);
        await RefreshAfterAsync("下書きを保存しました。");
    });

    private async Task PublishAsync()
    {
        var dialog = new ConfirmDialogViewModel("この版を公開しますか？", "公開すると項目と判定基準は変更できなくなります。", "公開する")
        {
            CheckLabel = "公開と同時に使用中にする（同じ点検票の旧版は使われなくなります。作成済みの予定は旧版のまま）",
            IsChecked = true,
        };
        if (!await Session.ShowAsync(dialog))
        {
            return;
        }

        var activate = dialog.IsChecked;
        await RunBusyAsync(async () =>
        {
            await Api.Templates.PublishAsync(_templateId, activate);
            await RefreshAfterAsync(activate ? "公開して使用中にしました。同じ点検票の旧版は使われなくなります。" : "公開しました。");
        });
    }

    private async Task DeleteAsync()
    {
        if (!await Session.ConfirmAsync("この下書きを削除しますか？", "下書きの項目もすべて削除されます。", "削除する", danger: true))
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            await Api.Templates.DeleteDraftAsync(_templateId);
            Session.InvalidateOptions();
            Template = null; // 未保存の確認を出さずに戻る
            Rows.Clear();
            await Session.NavigateAsync(new TemplatesViewModel(Session));
        });
    }

    private Task NextVersionAsync() => RunBusyAsync(async () =>
    {
        var next = await Api.Templates.CreateNextVersionAsync(_templateId);
        await Session.NavigateAsync(new TemplateEditorViewModel(Session, next.Id));
    });

    private async Task SetActiveAsync(bool active)
    {
        if (!active && !await Session.ConfirmAsync(
                "この版の使用をやめますか？",
                "使用中の版がなくなると、この点検票では新しい予定を登録できません。作成済みの予定には影響しません。",
                "使用をやめる",
                danger: true))
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var r = await Api.Templates.SetActiveAsync(_templateId, active);
            await RefreshAfterAsync(r.IsActive ? "この版を使用中にしました。" : "この版を使わないようにしました。");
        });
    }
}

/// <summary>点検票の編集欄の1行。値は <see cref="TemplateRow"/>（不変）で持ち、変更のたびに差し替える。</summary>
public sealed class TemplateRowEditor : ObservableObject
{
    private readonly TemplateEditorViewModel _owner;
    private TemplateRow _row;
    private string? _error;
    private int _index;
    private int _count;

    public TemplateRowEditor(TemplateEditorViewModel owner, TemplateRow row)
    {
        _owner = owner;
        _row = row;
        UpCommand = new RelayCommand(() => owner.Move(this, -1), () => _index > 0);
        DownCommand = new RelayCommand(() => owner.Move(this, 1), () => _index < _count - 1);
        RemoveCommand = new RelayCommand(() => owner.Remove(this));
    }

    public TemplateRow Row => _row;

    public string NumberText => (_index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public IReadOnlyList<Option> InputTypeOptions => _owner.InputTypeOptions;

    public string ItemName
    {
        get => _row.ItemName;
        set => Set(_row with { ItemName = value ?? string.Empty });
    }

    public Option? InputType
    {
        get => Option.Find(_owner.InputTypeOptions, _row.InputType.ToString());
        set
        {
            if (value?.AsEnum<Client.Api.InputType>() is { } t && t != _row.InputType)
            {
                // 数値以外にしたら単位・下限・上限を消す（隠れた値を送らない）
                Set(_row.WithInputType(t));
            }
        }
    }

    public bool IsNumeric => _row.InputType == Client.Api.InputType.Numeric;

    public string Min
    {
        get => _row.Min;
        set => Set(_row with { Min = value ?? string.Empty });
    }

    public string Max
    {
        get => _row.Max;
        set => Set(_row with { Max = value ?? string.Empty });
    }

    public string Unit
    {
        get => _row.Unit;
        set => Set(_row with { Unit = value ?? string.Empty });
    }

    public bool IsRequired
    {
        get => _row.IsRequired;
        set => Set(_row with { IsRequired = value });
    }

    public bool IsActive
    {
        get => _row.IsActive;
        set => Set(_row with { IsActive = value });
    }

    public string? Error
    {
        get => _error;
        set
        {
            if (SetProperty(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => Error is not null;

    public RelayCommand UpCommand { get; }

    public RelayCommand DownCommand { get; }

    public RelayCommand RemoveCommand { get; }

    internal void SetPosition(int index, int count)
    {
        _index = index;
        _count = count;
        OnPropertyChanged(nameof(NumberText));
        UpCommand.NotifyCanExecuteChanged();
        DownCommand.NotifyCanExecuteChanged();
    }

    private void Set(TemplateRow next)
    {
        if (next == _row)
        {
            return;
        }

        _row = next;
        Error = null;
        OnPropertiesChanged(nameof(ItemName), nameof(InputType), nameof(IsNumeric), nameof(Min), nameof(Max), nameof(Unit), nameof(IsRequired), nameof(IsActive));
        _owner.RowsChanged();
    }
}

public sealed class PublishedItemRow(TemplateItem i)
{
    public string NumberText { get; } = (i.DisplayOrder + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string ItemName { get; } = i.ItemName + (i.IsActive ? string.Empty : "（無効）");
    public string? Description { get; } = i.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public string Spec { get; } = Labels.InputType(i.InputType)
                                  + (i.InputType == InputType.Numeric ? $" {TemplateRows.RangeLabel(i.MinimumValue, i.MaximumValue, i.Unit)}" : string.Empty)
                                  + $"・{(i.IsRequired ? "必須" : "任意")}";
    public double RowOpacity { get; } = i.IsActive ? 1 : 0.6;
}

public sealed class TemplateVersionRow
{
    public TemplateVersionRow(TemplateSummary v, bool isCurrent, Func<Task> open)
    {
        VersionText = $"第{v.Version}版";
        ItemsText = $"{v.ItemCount}項目";
        IsCurrent = isCurrent;
        (StateText, StateTone) = TemplateState.Of(v.IsPublished, v.IsActive);
        OpenCommand = new AsyncCommand(open, () => !isCurrent);
    }

    public string VersionText { get; }
    public string ItemsText { get; }
    public bool IsCurrent { get; }
    public string StateText { get; }
    public ChipTone StateTone { get; }
    public AsyncCommand OpenCommand { get; }
}
