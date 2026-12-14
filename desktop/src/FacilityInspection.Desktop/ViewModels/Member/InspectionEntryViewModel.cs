using System.Collections.ObjectModel;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;

namespace FacilityInspection.Desktop.ViewModels.Member;

/// <summary>
/// 点検入力（MEM-103 / 詳細設計書 11.2）。
/// 1. 詳細を取得し Revision を保持  2. 下書き保存で新しい Revision を受け取る
/// 3. 完了は「未保存があれば下書き保存 → その Revision で完了」  4. 409 stale_revision は止めて再読込を促す
/// </summary>
public sealed class InspectionEntryViewModel : PageViewModel
{
    private readonly Guid _inspectionId;
    private InspectionDetail? _detail;
    private DateTimeOffset? _savedAt;

    public InspectionEntryViewModel(Session session, Guid inspectionId, InspectionDetail? preloaded = null)
        : base(session)
    {
        _inspectionId = inspectionId;
        Load = new LoadState(() => ReloadAsync(force: true));
        BackCommand = new AsyncCommand(() => Session.NavigateAsync(new MemberHomeViewModel(Session, _detail?.ScheduledDate)));
        SaveDraftCommand = new AsyncCommand(SaveDraftAsync, () => IsEditable && IsIdle && IsDirty);
        CompleteCommand = new AsyncCommand(CompleteAsync, () => IsEditable && IsIdle);
        StartCommand = new AsyncCommand(StartAsync, () => IsIdle);
        CancelStartCommand = new AsyncCommand(CancelStartAsync, () => IsIdle);
        if (preloaded is not null)
        {
            Apply(preloaded, force: true);
        }
    }

    public override string NavKey => "member-home";

    public LoadState Load { get; }

    public InspectionDetail? Detail
    {
        get => _detail;
        private set
        {
            if (SetProperty(ref _detail, value))
            {
                OnPropertyChanged(nameof(HasDetail));
            }
        }
    }

    public bool HasDetail => Detail is not null;

    public ObservableCollection<ResultEditorViewModel> Results { get; } = [];

    // ---- 見出し ----
    public string EquipmentCode => Detail?.EquipmentCode ?? string.Empty;

    public string EquipmentName => Detail?.EquipmentName ?? string.Empty;

    public string EquipmentTypeLabel => Detail is null ? string.Empty : Labels.EquipmentType(Detail.EquipmentType);

    public EquipmentType EquipmentType => Detail?.EquipmentType ?? EquipmentType.Other;

    public InspectionStatus Status => Detail?.Status ?? InspectionStatus.NotStarted;

    public string ScheduledDateText => Detail is null ? string.Empty : Format.DateJa(Detail.ScheduledDate);

    public string PlaceText => Detail is null ? string.Empty : $"{Detail.FactorySiteName} {Detail.LocationName}";

    public string TemplateText => Detail is null ? string.Empty : $"{Detail.TemplateName}（第{Detail.TemplateVersion}版）";

    public string StartedText => Format.DateTimeJa(Detail?.StartedAtUtc);

    // ---- 状態 ----
    public bool IsEditable => Detail?.Status == InspectionStatus.InProgress;

    public bool ShowReturnReason => Detail is { } d && !string.IsNullOrWhiteSpace(d.ReturnReason) && (d.Status == InspectionStatus.Returned || IsEditable);

    public string? ReturnReason => Detail?.ReturnReason;

    public bool ShowStartPanel => Detail?.Status is InspectionStatus.NotStarted or InspectionStatus.Returned;

    public string StartPanelText => Detail?.Status == InspectionStatus.NotStarted ? "まだ開始していません。" : "差戻し内容を確認し、再開して修正してください。";

    public string StartButtonText => Detail?.Status == InspectionStatus.NotStarted ? "点検を開始" : "再開して修正";

    public bool CanCancelStart => Detail is { } d && InspectionValues.CanCancelStart(d, IsDirty);

    public bool IsDirty => Detail is not null && Results.Any(r => r.IsDirty);

    public override bool HasUnsavedChanges => IsDirty;

    public IReadOnlyList<string> MissingRequired => IsEditable ? InspectionValues.MissingRequired(Detail!.Results, CurrentValues()) : [];

    public string SaveStateText => IsDirty
        ? "未保存の変更があります"
        : _savedAt is { } at ? $"保存済み {Format.DateTimeJa(at)}" : "変更はありません";

    public string MissingText => MissingRequired.Count > 0 ? $"必須の未入力 {MissingRequired.Count}件" : string.Empty;

    public string SaveButtonText => SaveDraftCommand.IsRunning ? "保存しています…" : $"下書き保存（{(OperatingSystem.IsMacOS() ? "⌘S" : "Ctrl+S")}）";

    public AsyncCommand BackCommand { get; }

    public AsyncCommand SaveDraftCommand { get; }

    public AsyncCommand CompleteCommand { get; }

    public AsyncCommand StartCommand { get; }

    public AsyncCommand CancelStartCommand { get; }

    public override async Task OnNavigatedToAsync()
    {
        if (Detail is null)
        {
            await ReloadAsync(force: true);
        }
    }

    /// <summary>詳細を読み直す。force=false のときは入力途中の内容を上書きしない（写真の追加・削除のあとなど）。</summary>
    public Task ReloadAsync(bool force) => Load.RunAsync(async ct =>
    {
        var d = await Api.Inspections.GetAsync(_inspectionId, ct);
        ct.ThrowIfCancellationRequested();
        Apply(d, force);
    });

    /// <summary>ResultEditor から：入力が変わった。</summary>
    internal void OnValueChanged() => RaiseState();

    /// <summary>PhotoPanel から：写真の追加・削除で Revision が進んだ。</summary>
    internal Task OnPhotosChangedAsync() => ReloadAsync(force: false);

    internal long CurrentRevision => Detail?.Revision ?? 0;

    protected override void OnBusyChanged()
    {
        foreach (var r in Results)
        {
            r.RefreshEditable();
        }

        RaiseState();
    }

    private void Apply(InspectionDetail d, bool force)
    {
        var keepInput = !force && IsDirty;
        Detail = d;
        // 同じ点検票の項目なら編集欄を使い回す（入力途中の値・コメント欄の開閉を保つ）
        var sameItems = Results.Count == d.Results.Count && Results.Select(r => r.Result.TemplateItemId).SequenceEqual(d.Results.Select(r => r.TemplateItemId));
        if (sameItems)
        {
            for (var i = 0; i < d.Results.Count; i++)
            {
                Results[i].Update(d.Results[i], resetValue: !keepInput);
            }
        }
        else
        {
            Results.Clear();
            foreach (var r in d.Results)
            {
                Results.Add(new ResultEditorViewModel(this, r));
            }
        }

        OnPropertiesChanged(
            nameof(EquipmentCode), nameof(EquipmentName), nameof(EquipmentTypeLabel), nameof(EquipmentType), nameof(Status),
            nameof(ScheduledDateText), nameof(PlaceText), nameof(TemplateText), nameof(StartedText), nameof(IsEditable),
            nameof(ShowReturnReason), nameof(ReturnReason), nameof(ShowStartPanel), nameof(StartPanelText), nameof(StartButtonText));
        RaiseState();
    }

    private void RaiseState()
    {
        OnPropertiesChanged(nameof(IsDirty), nameof(CanCancelStart), nameof(MissingRequired), nameof(SaveStateText), nameof(MissingText), nameof(SaveButtonText));
        SaveDraftCommand.NotifyCanExecuteChanged();
        CompleteCommand.NotifyCanExecuteChanged();
        StartCommand.NotifyCanExecuteChanged();
        CancelStartCommand.NotifyCanExecuteChanged();
    }

    private Dictionary<Guid, ItemValue> CurrentValues() => Results.ToDictionary(r => r.Result.TemplateItemId, r => r.Value);

    private void HandleError(Exception e)
    {
        Notice = e is ApiError { IsStale: true }
            ? new NoticeViewModel(NoticeKind.Stale, "他の端末でこの点検が更新されました。最新の内容を読み込んでから続けてください。", "最新の内容を読み込む", new AsyncCommand(ReloadFreshAsync))
            : NoticeViewModel.Error(e);
    }

    private async Task ReloadFreshAsync()
    {
        Notice = null;
        await ReloadAsync(force: true);
    }

    /// <summary>下書き保存。成功したら新しい Revision を返す。入力に誤りがあれば null。</summary>
    private async Task<long?> SaveAsync(InspectionDetail d)
    {
        var built = InspectionValues.BuildDraftItems(d.Results, CurrentValues());
        foreach (var r in Results)
        {
            r.InvalidMessage = built.Invalid.TryGetValue(r.Result.TemplateItemId, out var message) ? message : null;
        }

        if (!built.Ok)
        {
            Notice = NoticeViewModel.Error("入力内容に誤りがあります。赤く表示された項目を確認してください。");
            return null;
        }

        var state = await Api.Inspections.SaveDraftAsync(d.Id, d.Revision, built.Items!);
        _savedAt = state.SavedAtUtc;
        await ReloadAsync(force: true);
        return state.Revision;
    }

    private Task SaveDraftAsync() => RunBusyAsync(
        async () =>
        {
            if (Detail is not { } d || !IsDirty)
            {
                return;
            }

            OnPropertyChanged(nameof(SaveButtonText));
            if (await SaveAsync(d) is not null)
            {
                Notice = NoticeViewModel.Info("下書きを保存しました。");
            }
        },
        e =>
        {
            HandleError(e);
            return true;
        });

    private async Task CompleteAsync()
    {
        if (Detail is not { } d)
        {
            return;
        }

        var missing = MissingRequired;
        var dirty = IsDirty;
        var ok = await Session.ConfirmAsync(
            "点検を完了しますか？",
            missing.Count > 0 ? string.Empty : "完了すると管理者の承認待ちになり、差し戻されるまで修正できません。",
            "完了する",
            warning: missing.Count > 0 ? $"必須の未入力があります：{string.Join("、", missing)}" : null,
            note: dirty ? "未保存の変更は、完了の前に保存します。" : null);
        if (!ok)
        {
            return;
        }

        await RunBusyAsync(
            async () =>
            {
                // 未保存の変更があれば先に保存し、そのレスポンスの Revision で完了する（保存に失敗したら完了しない）
                var revision = dirty ? await SaveAsync(d) : d.Revision;
                if (revision is null)
                {
                    return;
                }

                await Api.Inspections.CompleteAsync(d.Id, revision.Value);
                await ReloadAsync(force: true);
                Notice = NoticeViewModel.Info("点検を完了しました。管理者の承認を待っています。");
            },
            e =>
            {
                HandleError(e);
                return true;
            });
    }

    private async Task StartAsync()
    {
        if (Detail is not { } d)
        {
            return;
        }

        if (d.Status == InspectionStatus.NotStarted)
        {
            var ok = await Session.ConfirmAsync(
                "点検を開始しますか？",
                "開始すると状態が「実施中」になります。何も入力していなければ「開始を取り消す」で元に戻せます。",
                "開始する");
            if (!ok)
            {
                return;
            }
        }

        await RunBusyAsync(
            async () =>
            {
                var fresh = await Api.Schedules.StartAsync(d.ScheduleId, d.Revision);
                Notice = null;
                Apply(fresh, force: true);
            },
            e =>
            {
                HandleError(e);
                return true;
            });
    }

    private async Task CancelStartAsync()
    {
        if (Detail is not { } d)
        {
            return;
        }

        var ok = await Session.ConfirmAsync("開始を取り消しますか？", "この点検は「未実施」に戻り、点検予定の画面に戻ります。", "取り消す", "点検を続ける");
        if (!ok)
        {
            return;
        }

        await RunBusyAsync(
            async () =>
            {
                await Api.Inspections.CancelStartAsync(d.Id, d.Revision);
                Results.Clear(); // 未保存の確認を出さずに戻る
                await Session.NavigateAsync(new MemberHomeViewModel(Session, d.ScheduledDate));
            },
            e =>
            {
                HandleError(e);
                return true;
            });
    }
}
