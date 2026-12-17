using System.Text.Json;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Controls;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;
using FacilityInspection.Desktop.ViewModels.Member;

namespace FacilityInspection.Desktop.ViewModels.Admin;

/// <summary>担当者管理（ADM-211 / WEB-ADM-012）。削除はせず、不要になったら無効にする。</summary>
public sealed class OperatorsViewModel : PageViewModel
{
    public const string PasswordHint = "10文字以上で、数字と英小文字を含めてください。";

    private readonly Debouncer _debounce = new(TimeSpan.FromMilliseconds(300));
    private Option? _role = Option.All;
    private string _query = string.Empty;
    private bool _includeInactive = true;
    private IReadOnlyList<OperatorRow> _rows = [];

    public OperatorsViewModel(Session session)
        : base(session)
    {
        RoleOptions = Option.WithAll([new(nameof(Client.Api.Role.Inspector), Labels.Role(Client.Api.Role.Inspector)), new(nameof(Client.Api.Role.MaintenanceManager), Labels.Role(Client.Api.Role.MaintenanceManager))]);
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(20, ReloadAsync);
        CreateCommand = new AsyncCommand(CreateAsync);
    }

    public override string NavKey => "operators";

    public IReadOnlyList<Option> RoleOptions { get; }

    public Option? Role
    {
        get => _role;
        set
        {
            if (SetProperty(ref _role, value) && value is not null)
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

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<OperatorRow> Rows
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
        var page = await Api.Operators.SearchAsync(
            new ListQuery(Pager.Page, Pager.PageSize, Q: string.IsNullOrWhiteSpace(Query) ? null : Query.Trim()),
            Role?.AsEnum<Client.Api.Role>(),
            IncludeInactive,
            ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(o => new OperatorRow(o, o.Id == Session.Me.OperatorId, this)).ToList();
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });

    internal async Task EditAsync(Operator op)
    {
        var dialog = new OperatorEditDialogViewModel(Api, op);
        if (await Session.ShowAsync(dialog) && dialog.Saved is { } saved)
        {
            await DoneAsync($"{saved.DisplayName}を保存しました。");
        }
    }

    internal async Task ResetPasswordAsync(Operator op)
    {
        var dialog = new OperatorPasswordDialogViewModel(Api, op);
        if (await Session.ShowAsync(dialog))
        {
            await DoneAsync($"{op.DisplayName}のパスワードを再設定しました。新しいパスワードを本人に伝えてください。");
        }
    }

    internal async Task ToggleAsync(Operator op)
    {
        var ok = await Session.ConfirmAsync(
            $"{op.DisplayName}を{(op.IsActive ? "無効" : "有効")}にしますか？",
            op.IsActive
                ? "無効にするとログインできなくなり、ログイン中の場合も次の操作からログアウトされます。割り当て済みの予定はそのまま残ります。"
                : "有効にするとログインできるようになります。",
            op.IsActive ? "無効にする" : "有効にする",
            danger: op.IsActive);
        if (!ok)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var updated = await Api.Operators.SetActiveAsync(op.Id, !op.IsActive);
            await DoneAsync($"{updated.DisplayName}を{(updated.IsActive ? "有効" : "無効")}にしました。{(updated.IsActive ? string.Empty : "ログイン中の場合も次の操作からログアウトされます。")}");
        });
    }

    private async Task CreateAsync()
    {
        var dialog = new OperatorCreateDialogViewModel(Api);
        if (await Session.ShowAsync(dialog) && dialog.Saved is { } saved)
        {
            await DoneAsync($"{saved.DisplayName}（{saved.LoginId}）を追加しました。");
        }
    }

    private async Task DoneAsync(string text)
    {
        Notice = NoticeViewModel.Info(text);
        Session.InvalidateOptions();
        await ReloadAsync();
    }

    private void FilterChanged()
    {
        Pager.Reset();
        _ = ReloadAsync();
    }
}

public sealed class OperatorRow
{
    public OperatorRow(Operator op, bool isSelf, OperatorsViewModel owner)
    {
        DisplayName = op.DisplayName;
        LoginId = op.LoginId;
        IsSelf = isSelf;
        Sub = $"{Labels.Role(op.Role)}・最終ログイン {Format.DateTimeJa(op.LastLoginAtUtc)}";
        IsLockedOut = op.IsLockedOut;
        IsActive = op.IsActive;
        ToggleText = op.IsActive ? "無効にする" : "有効にする";
        EditCommand = new AsyncCommand(() => owner.EditAsync(op));
        PasswordCommand = new AsyncCommand(() => owner.ResetPasswordAsync(op));
        // 自分自身は無効にできない
        ToggleCommand = new AsyncCommand(() => owner.ToggleAsync(op), () => !(isSelf && op.IsActive));
    }

    public string DisplayName { get; }
    public string LoginId { get; }
    public bool IsSelf { get; }
    public string Sub { get; }
    public bool IsLockedOut { get; }
    public bool IsActive { get; }
    public string ActiveText => IsActive ? "✓ 有効" : "－ 無効";
    public ChipTone ActiveTone => IsActive ? ChipTone.Safe : ChipTone.Neutral;
    public string ToggleText { get; }
    public AsyncCommand EditCommand { get; }
    public AsyncCommand PasswordCommand { get; }
    public AsyncCommand ToggleCommand { get; }
}

/// <summary>ロールの選択（2択のラジオボタン）。</summary>
public abstract class OperatorDialogBase : FormDialogViewModel
{
    private Role _role;

    protected OperatorDialogBase(string title, string submitLabel, Role role)
        : base(title, submitLabel)
    {
        _role = role;
    }

    public Role SelectedRole => _role;

    public bool IsInspector
    {
        get => _role == Role.Inspector;
        set
        {
            if (value)
            {
                SetRole(Role.Inspector);
            }
        }
    }

    public bool IsManager
    {
        get => _role == Role.MaintenanceManager;
        set
        {
            if (value)
            {
                SetRole(Role.MaintenanceManager);
            }
        }
    }

    public string InspectorLabel => Labels.Role(Role.Inspector);

    public string ManagerLabel => Labels.Role(Role.MaintenanceManager);

    public string? RoleError => FieldError("role");

    private void SetRole(Role role)
    {
        if (_role != role)
        {
            _role = role;
            OnPropertiesChanged(nameof(IsInspector), nameof(IsManager), nameof(SelectedRole));
        }
    }
}

public sealed class OperatorCreateDialogViewModel : OperatorDialogBase
{
    private readonly ApiClient _api;
    private string _loginId = string.Empty;
    private string _displayName = string.Empty;
    private string _password = string.Empty;
    private bool _showPassword;

    public OperatorCreateDialogViewModel(ApiClient api)
        : base("担当者を追加", "追加する", Role.Inspector)
    {
        _api = api;
    }

    public Operator? Saved { get; private set; }

    public string PasswordHint => OperatorsViewModel.PasswordHint;

    public string LoginId
    {
        get => _loginId;
        set => SetProperty(ref _loginId, value);
    }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public bool ShowPassword
    {
        get => _showPassword;
        set => SetProperty(ref _showPassword, value);
    }

    public string? LoginIdError => FieldError("loginId");

    public string? DisplayNameError => FieldError("displayName");

    public string? PasswordError => FieldError("password");

    protected override async Task SubmitCoreAsync()
        => Saved = await _api.Operators.CreateAsync(LoginId, DisplayName, SelectedRole, Password);
}

public sealed class OperatorEditDialogViewModel : OperatorDialogBase
{
    private readonly ApiClient _api;
    private readonly Operator _op;
    private string _displayName;

    public OperatorEditDialogViewModel(ApiClient api, Operator op)
        : base($"{op.LoginId} を編集", "保存", op.Role ?? Role.Inspector)
    {
        _api = api;
        _op = op;
        _displayName = op.DisplayName;
    }

    public Operator? Saved { get; private set; }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string? DisplayNameError => FieldError("displayName");

    protected override async Task SubmitCoreAsync()
        => Saved = await _api.Operators.UpdateAsync(_op.Id, DisplayName, SelectedRole);
}

public sealed class OperatorPasswordDialogViewModel : FormDialogViewModel
{
    private readonly ApiClient _api;
    private readonly Operator _op;
    private string _password = string.Empty;
    private bool _showPassword;

    public OperatorPasswordDialogViewModel(ApiClient api, Operator op)
        : base($"{op.DisplayName} のパスワード再設定", "再設定する")
    {
        _api = api;
        _op = op;
    }

    public string PasswordHint => $"{OperatorsViewModel.PasswordHint} ログイン中の端末は次の確認時にログアウトされ、ロックも解除されます。";

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public bool ShowPassword
    {
        get => _showPassword;
        set => SetProperty(ref _showPassword, value);
    }

    public string? NewPasswordError => FieldError("newPassword") ?? FieldError("password");

    protected override Task SubmitCoreAsync() => _api.Operators.ResetPasswordAsync(_op.Id, Password);
}

/// <summary>操作履歴（ADM-212 / WEB-ADM-013）。読み取り専用。</summary>
public sealed class AuditLogsViewModel : PageViewModel
{
    private DateTime? _from;
    private DateTime? _to;
    private IReadOnlyList<Option> _operatorOptions = [Option.All];
    private Option? _operator = Option.All;
    private Option? _action = Option.All;
    private Option? _entity = Option.All;
    private Option? _result = Option.All;
    private IReadOnlyList<AuditLogRow> _rows = [];

    public AuditLogsViewModel(Session session)
        : base(session)
    {
        var today = session.Today;
        _from = Dates.ToDateTime(today.AddDays(-6));
        _to = Dates.ToDateTime(today);
        ActionOptions = Option.WithAll(Labels.AuditActions.Select(a => new Option(a.ToString(), Labels.AuditAction(a))));
        EntityOptions = Option.WithAll(Labels.AuditEntities.Select(e => new Option(e.ToString(), Labels.AuditEntity(e))));
        ResultOptions = Option.WithAll([new("true", "成功"), new("false", "失敗")]);
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
        Pager = new PagerViewModel(10, ReloadAsync);
    }

    public override string NavKey => "audit-logs";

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

    public IReadOnlyList<Option> OperatorOptions
    {
        get => _operatorOptions;
        private set => SetProperty(ref _operatorOptions, value);
    }

    public Option? Operator
    {
        get => _operator;
        set
        {
            if (SetProperty(ref _operator, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public IReadOnlyList<Option> ActionOptions { get; }

    public Option? Action
    {
        get => _action;
        set
        {
            if (SetProperty(ref _action, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public IReadOnlyList<Option> EntityOptions { get; }

    public Option? Entity
    {
        get => _entity;
        set
        {
            if (SetProperty(ref _entity, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public IReadOnlyList<Option> ResultOptions { get; }

    public Option? Result
    {
        get => _result;
        set
        {
            if (SetProperty(ref _result, value) && value is not null)
            {
                FilterChanged();
            }
        }
    }

    public LoadState Load { get; }

    public PagerViewModel Pager { get; }

    public IReadOnlyList<AuditLogRow> Rows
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

    public override async Task OnNavigatedToAsync() => await Task.WhenAll(LoadOperatorsAsync(), ReloadAsync());

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var page = await Api.Audit.SearchAsync(
            new AuditSearch(
                Dates.ToDateOnly(From),
                Dates.ToDateOnly(To),
                Operator?.AsGuid,
                Action?.AsEnum<AuditActionType>(),
                Entity?.AsEnum<AuditEntityType>(),
                Succeeded: Result is { IsEmpty: false } r ? r.Key == "true" : null,
                Page: Pager.Page,
                PageSize: Pager.PageSize),
            ct);
        ct.ThrowIfCancellationRequested();
        Pager.Apply(page);
        Rows = page.Items.Select(l => new AuditLogRow(l)).ToList();
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows));
    });

    private async Task LoadOperatorsAsync()
    {
        try
        {
            var ops = await Session.OperatorOptionsAsync();
            OperatorOptions = Option.WithAll(ops.Select(o => new Option(o.Id.ToString(), $"{o.DisplayName}（{o.LoginId}）")));
            _operator = Option.All;
            OnPropertyChanged(nameof(Operator));
        }
        catch (ApiError)
        {
        }
    }

    private void FilterChanged()
    {
        Pager.Reset();
        _ = ReloadAsync();
    }
}

public sealed class AuditLogRow
{
    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // 日本語をそのまま表示する
    };

    public AuditLogRow(AuditLog log)
    {
        When = Format.DateTimeJa(log.OccurredAtUtc);
        Action = Labels.AuditAction(log.ActionType);
        Entity = Labels.AuditEntity(log.EntityType);
        Operator = log.OperatorName ?? "（操作者不明）";
        Reason = string.IsNullOrWhiteSpace(log.Reason) ? null : $"理由：{log.Reason}";
        Succeeded = log.Succeeded;
        ResultText = log.Succeeded ? "✓ 成功" : "✕ 失敗";
        ResultTone = log.Succeeded ? ChipTone.Safe : ChipTone.Danger;
        Before = Json(log.Before);
        After = Json(log.After);
        Ids = $"対象ID {log.EntityId?.ToString() ?? "—"}" + (log.CorrelationId is { } c ? $"・相関ID {c}" : string.Empty);
        HasDetail = log.Before is not null || log.After is not null || log.Reason is not null || log.CorrelationId is not null;
    }

    public string When { get; }
    public string Action { get; }
    public string Entity { get; }
    public string Operator { get; }
    public string? Reason { get; }
    public bool HasReason => Reason is not null;
    public bool Succeeded { get; }
    public string ResultText { get; }
    public ChipTone ResultTone { get; }
    public string Before { get; }
    public string After { get; }
    public string Ids { get; }
    public bool HasDetail { get; }

    private static string Json(JsonElement? value)
        => value is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } v ? JsonSerializer.Serialize(v, Pretty) : "—";
}
