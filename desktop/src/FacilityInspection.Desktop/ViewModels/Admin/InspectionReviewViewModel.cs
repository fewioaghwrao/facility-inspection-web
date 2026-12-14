using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.ViewModels.Admin;

public enum ReviewBack { Inspections, Approvals, Abnormal, Dashboard }

/// <summary>
/// 点検実施詳細／承認・差戻し（ADM-203・ADM-207 / WEB-ADM-003・007・008）。
/// 承認・差戻しは表示時の Revision を送り、他の管理者が先に処理していれば 409 で止める。
/// </summary>
public sealed class InspectionReviewViewModel : PageViewModel
{
    private readonly Guid _inspectionId;
    private readonly ReviewBack _back;
    private InspectionDetail? _detail;
    private IReadOnlyList<ResultRowViewModel> _results = [];

    public InspectionReviewViewModel(Session session, Guid inspectionId, ReviewBack back)
        : base(session)
    {
        _inspectionId = inspectionId;
        _back = back;
        Load = new LoadState(ReloadAsync);
        Trail = new AuditTrailViewModel(session.Api, inspectionId);
        BackCommand = new AsyncCommand(GoBackAsync);
        ApproveCommand = new AsyncCommand(ApproveAsync, () => IsIdle);
        ReturnCommand = new AsyncCommand(ReturnAsync, () => IsIdle);
    }

    public override string NavKey => _back switch
    {
        ReviewBack.Approvals => "approvals",
        ReviewBack.Abnormal => "abnormal",
        ReviewBack.Dashboard => "dashboard",
        _ => "inspections",
    };

    public string BackLabel => _back switch
    {
        ReviewBack.Approvals => "‹ 承認待ちへ戻る",
        ReviewBack.Abnormal => "‹ 異常一覧へ戻る",
        ReviewBack.Dashboard => "‹ ダッシュボードへ戻る",
        _ => "‹ 点検実施状況へ戻る",
    };

    public LoadState Load { get; }

    public AuditTrailViewModel Trail { get; }

    public InspectionDetail? Detail
    {
        get => _detail;
        private set
        {
            if (SetProperty(ref _detail, value))
            {
                OnPropertiesChanged(
                    nameof(HasDetail), nameof(EquipmentCode), nameof(EquipmentName), nameof(EquipmentTypeLabel), nameof(EquipmentType), nameof(Status),
                    nameof(AbnormalText), nameof(HasAbnormal), nameof(ScheduledDateText), nameof(IsScheduleCancelled), nameof(PlaceText), nameof(TemplateText),
                    nameof(AssigneeText), nameof(StartedText), nameof(CompletedText), nameof(ReviewedText), nameof(HasReturnReason), nameof(ReturnReasonTitle),
                    nameof(ReturnReason), nameof(IsReviewable), nameof(ReviewWarning), nameof(HasNoResults));
            }
        }
    }

    public bool HasDetail => Detail is not null;

    public string EquipmentCode => Detail?.EquipmentCode ?? string.Empty;

    public string EquipmentName => Detail?.EquipmentName ?? string.Empty;

    public string EquipmentTypeLabel => Detail is null ? string.Empty : Labels.EquipmentType(Detail.EquipmentType);

    public EquipmentType EquipmentType => Detail?.EquipmentType ?? EquipmentType.Other;

    public InspectionStatus Status => Detail?.Status ?? InspectionStatus.NotStarted;

    public string AbnormalText => $"▲ 異常 {Detail?.AbnormalCount ?? 0}";

    public bool HasAbnormal => Detail?.AbnormalCount > 0;

    public string ScheduledDateText => Detail is null ? string.Empty : Format.DateJa(Detail.ScheduledDate);

    public bool IsScheduleCancelled => Detail?.IsScheduleCancelled == true;

    public string PlaceText => Detail is null ? string.Empty : $"{Detail.FactorySiteName} {Detail.LocationName}";

    public string TemplateText => Detail is null ? string.Empty : $"{Detail.TemplateName}（{Detail.TemplateCode} 第{Detail.TemplateVersion}版）";

    public string AssigneeText => Detail is not { } d
        ? string.Empty
        : d.PerformedByOperatorName is { } p && p != d.AssignedOperatorName ? $"{d.AssignedOperatorName}（実施 {p}）" : d.AssignedOperatorName;

    public string StartedText => Format.DateTimeJa(Detail?.StartedAtUtc);

    public string CompletedText => Format.DateTimeJa(Detail?.CompletedAtUtc);

    public string ReviewedText => Format.DateTimeJa(Detail?.ReviewedAtUtc);

    public bool HasReturnReason => !string.IsNullOrWhiteSpace(Detail?.ReturnReason);

    public string ReturnReasonTitle => Detail?.Status == InspectionStatus.Returned ? "差戻し理由" : "前回の差戻し理由";

    public string? ReturnReason => Detail?.ReturnReason;

    public bool IsReviewable => Detail is { Status: InspectionStatus.Completed, IsScheduleCancelled: false };

    public string? ReviewWarning => Detail?.AbnormalCount > 0 ? $"異常が {Detail.AbnormalCount} 件あります。" : null;

    public IReadOnlyList<ResultRowViewModel> Results
    {
        get => _results;
        private set
        {
            if (SetProperty(ref _results, value))
            {
                OnPropertyChanged(nameof(HasNoResults));
            }
        }
    }

    public bool HasNoResults => Detail is not null && Results.Count == 0;

    public AsyncCommand BackCommand { get; }

    public AsyncCommand ApproveCommand { get; }

    public AsyncCommand ReturnCommand { get; }

    public override async Task OnNavigatedToAsync() => await Task.WhenAll(ReloadAsync(), Trail.ReloadAsync());

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var d = await Api.Inspections.GetAsync(_inspectionId, ct);
        ct.ThrowIfCancellationRequested();
        Detail = d;
        Results = d.Results.Select(r => new ResultRowViewModel(Session, r)).ToList();
    });

    protected override void OnBusyChanged()
    {
        ApproveCommand.NotifyCanExecuteChanged();
        ReturnCommand.NotifyCanExecuteChanged();
    }

    private Task GoBackAsync() => Session.NavigateAsync(_back switch
    {
        ReviewBack.Approvals => InspectionWorklistViewModel.Approvals(Session),
        ReviewBack.Abnormal => new AbnormalListViewModel(Session),
        ReviewBack.Dashboard => new DashboardViewModel(Session),
        _ => InspectionWorklistViewModel.AllInspections(Session),
    });

    private async Task ApproveAsync()
    {
        if (Detail is not { } d)
        {
            return;
        }

        var ok = await Session.ConfirmAsync(
            "この点検を承認しますか？",
            "承認すると、この点検結果は確定し、以後は変更できません。",
            "承認する",
            warning: d.AbnormalCount > 0 ? $"異常が {d.AbnormalCount} 件含まれています。" : null);
        if (!ok)
        {
            return;
        }

        await RunBusyAsync(
            async () =>
            {
                await Api.Inspections.ApproveAsync(d.Id, d.Revision);
                await AfterChangeAsync("承認しました。");
            },
            HandleError);
    }

    private async Task ReturnAsync()
    {
        if (Detail is not { } d)
        {
            return;
        }

        var dialog = new ReturnDialogViewModel(Api, d);
        if (await Session.ShowAsync(dialog))
        {
            await AfterChangeAsync("差し戻しました。担当者が修正して再度完了すると、承認待ちに戻ります。");
        }
        else if (dialog.Failure is { } e)
        {
            HandleError(e);
        }
    }

    private async Task AfterChangeAsync(string text)
    {
        Notice = NoticeViewModel.Info(text);
        await Task.WhenAll(ReloadAsync(), Trail.ReloadAsync());
    }

    private bool HandleError(Exception e)
    {
        Notice = e is ApiError { IsStale: true } or ApiError { Code: ErrorCodes.InvalidTransition }
            ? new NoticeViewModel(NoticeKind.Stale, "この点検は他の操作で更新されています。最新の内容を読み込んでから判断してください。", "最新の内容を読み込む", new AsyncCommand(async () =>
            {
                Notice = null;
                await Task.WhenAll(ReloadAsync(), Trail.ReloadAsync());
            }))
            : NoticeViewModel.Error(e);
        return true;
    }
}

/// <summary>差戻し（理由 1～500文字）。入力の誤り（422）はダイアログ内に出し、競合（409）は画面に戻して知らせる。</summary>
public sealed class ReturnDialogViewModel : FormDialogViewModel
{
    public const int ReasonMax = 500;

    private readonly ApiClient _api;
    private readonly InspectionDetail _detail;
    private string _reason = string.Empty;

    public ReturnDialogViewModel(ApiClient api, InspectionDetail detail)
        : base("差戻し", "差し戻す", danger: true)
    {
        _api = api;
        _detail = detail;
    }

    /// <summary>ダイアログを閉じて画面で知らせるべき失敗（競合など）。</summary>
    public Exception? Failure { get; private set; }

    public string Reason
    {
        get => _reason;
        set
        {
            if (SetProperty(ref _reason, value))
            {
                OnPropertiesChanged(nameof(ReasonHint), nameof(ReasonError));
            }
        }
    }

    public string ReasonHint => $"担当者に表示されます。{Reason.Trim().Length}／{ReasonMax}文字";

    public string? ReasonError => Reason.Trim().Length > ReasonMax ? $"{ReasonMax}文字以内で入力してください。" : FieldError("reason");

    protected override bool Validate()
    {
        if (Reason.Trim().Length == 0)
        {
            ErrorMessage = "差戻し理由を入力してください。";
            return false;
        }

        return Reason.Trim().Length <= ReasonMax;
    }

    protected override async Task SubmitCoreAsync()
    {
        try
        {
            await _api.Inspections.ReturnForCorrectionAsync(_detail.Id, _detail.Revision, Reason.Trim());
        }
        catch (ApiError e) when (e.Status != 422)
        {
            Failure = e;
            Close(false);
        }
    }
}
