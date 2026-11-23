using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.InspectionTemplates;

namespace FacilityInspection.Domain.Inspections;

/// <summary>
/// 点検実績。状態遷移と Revision（楽観的同時実行制御）を持つ集約ルート。
/// 状態を変える操作はすべて <see cref="EnsureRevision"/> 済みであることを前提に Revision を+1する（詳細設計書 4.10 / 8.1）。
/// </summary>
public sealed class Inspection : EntityBase
{
    public const int ReturnReasonMaxLength = 500;

    private readonly List<InspectionResult> _results = [];

    private Inspection()
    {
    }

    public Inspection(Guid id, Guid inspectionScheduleId, DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        InspectionScheduleId = Guard.NotEmpty(inspectionScheduleId, nameof(InspectionScheduleId));
        Status = InspectionStatus.NotStarted;
        Revision = 1;
    }

    public Guid InspectionScheduleId { get; private set; }

    public InspectionStatus Status { get; private set; }

    public Guid? PerformedByOperatorId { get; private set; }

    public DateTimeOffset? StartedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public DateTimeOffset? ReviewedAtUtc { get; private set; }

    public string? ReturnReason { get; private set; }

    public long Revision { get; private set; }

    public IReadOnlyCollection<InspectionResult> Results => _results.AsReadOnly();

    public bool IsEditable => Status == InspectionStatus.InProgress;

    public void EnsureRevision(long expectedRevision)
    {
        if (expectedRevision != Revision)
        {
            throw new StaleRevisionException(expectedRevision, Revision);
        }
    }

    /// <summary>
    /// 開始・再開。NotStarted/Returned → InProgress。InProgress は同じ実施者なら継続（変更なし＝false）。
    /// 担当者が予定の割当者かどうかは Application が検証する。
    /// </summary>
    /// <param name="templateItems">初回開始時に空スナップショットを作るためのテンプレート項目（公開済み版）。</param>
    public bool StartOrResume(
        Guid operatorId,
        IEnumerable<InspectionTemplateItem> templateItems,
        Func<Guid> newId,
        DateTimeOffset nowUtc)
    {
        Guard.NotEmpty(operatorId, nameof(operatorId));
        if (PerformedByOperatorId is { } performer && performer != operatorId)
        {
            throw new DomainException(DomainErrorCodes.NotAssigned, "この点検は別の担当者が実施しています。");
        }

        if (Status == InspectionStatus.InProgress)
        {
            return false;
        }

        TransitionTo(InspectionStatus.InProgress);
        PerformedByOperatorId = operatorId;
        StartedAtUtc ??= Guard.Utc(nowUtc);

        if (_results.Count == 0)
        {
            foreach (var item in templateItems.Where(i => i.IsActive).OrderBy(i => i.DisplayOrder))
            {
                _results.Add(new InspectionResult(newId(), Id, item, nowUtc));
            }

            if (_results.Count == 0)
            {
                throw new DomainException(DomainErrorCodes.ValidationFailed, "テンプレートに有効な点検項目がありません。");
            }
        }

        BumpRevision(nowUtc);
        return true;
    }

    /// <summary>
    /// 開始の取消（誤って開始したとき用）。InProgress → NotStarted に戻し、実施者・開始日時と空の結果スナップショットを外す。
    /// 初回の開始で、値・コメントが何も保存されていない場合だけ許可する（写真の有無は Application が確認する）。
    /// </summary>
    /// <returns>削除する結果（Application が DbContext から削除する）。</returns>
    public IReadOnlyList<InspectionResult> CancelStart(DateTimeOffset nowUtc)
    {
        EnsureStatus(InspectionStatus.InProgress, "実施中の点検のみ開始を取り消せます。");
        if (CompletedAtUtc is not null)
        {
            throw new InvalidStateTransitionException("差戻し後に再開した点検は開始を取り消せません。");
        }

        if (_results.Any(r => r.HasValue || !string.IsNullOrWhiteSpace(r.Comment)))
        {
            throw new InvalidStateTransitionException("入力済みの項目があるため開始を取り消せません。");
        }

        var removed = _results.ToList();
        _results.Clear();
        Status = InspectionStatus.NotStarted;
        PerformedByOperatorId = null;
        StartedAtUtc = null;
        BumpRevision(nowUtc);
        return removed;
    }

    /// <summary>
    /// 下書き保存。全項目スナップショット送信が前提で、重複・欠落・余剰は拒否する。必須未入力は許可（詳細設計書 6.4）。
    /// </summary>
    public void SaveDraft(IReadOnlyCollection<ResultInput> inputs, DateTimeOffset nowUtc)
    {
        EnsureStatus(InspectionStatus.InProgress, "実施中の点検のみ保存できます。");
        ValidateItemSet(inputs.Select(i => i.TemplateItemId).ToList());

        foreach (var input in inputs)
        {
            var result = _results.Single(r => r.InspectionTemplateItemId == input.TemplateItemId);
            result.SetValue(input, nowUtc);
        }

        BumpRevision(nowUtc);
    }

    /// <summary>
    /// 完了。DB保存済みの結果を正とし、有効テンプレート項目と結果の集合一致・必須入力を検証する（詳細設計書 6.5）。
    /// </summary>
    public void Complete(IEnumerable<InspectionTemplateItem> activeTemplateItems, DateTimeOffset nowUtc)
    {
        EnsureStatus(InspectionStatus.InProgress, "実施中の点検のみ完了できます。");
        var items = activeTemplateItems.Where(i => i.IsActive).ToList();

        var expected = items.Select(i => i.Id).ToHashSet();
        var actual = _results.Select(r => r.InspectionTemplateItemId).ToList();
        if (actual.Count != actual.Distinct().Count() || !expected.SetEquals(actual))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "点検結果とテンプレート項目が一致しません。");
        }

        var missing = items
            .Where(i => i.IsRequired)
            .Select(i => _results.Single(r => r.InspectionTemplateItemId == i.Id))
            .Where(r => !r.HasValue)
            .Select(r => r.ItemName)
            .ToList();
        if (missing.Count > 0)
        {
            throw new RequiredItemsMissingException(missing);
        }

        TransitionTo(InspectionStatus.Completed);
        CompletedAtUtc = Guard.Utc(nowUtc);
        BumpRevision(nowUtc);
    }

    public void Approve(DateTimeOffset nowUtc)
    {
        TransitionTo(InspectionStatus.Approved);
        ReviewedAtUtc = Guard.Utc(nowUtc);
        BumpRevision(nowUtc);
    }

    public void Return(string reason, DateTimeOffset nowUtc)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > ReturnReasonMaxLength)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"差戻し理由は1～{ReturnReasonMaxLength}文字で入力してください。");
        }

        TransitionTo(InspectionStatus.Returned);
        ReturnReason = trimmed;
        ReviewedAtUtc = Guard.Utc(nowUtc);
        BumpRevision(nowUtc);
    }

    /// <summary>
    /// 開始前の予定が変更・取消されたことを記録し Revision を進める。
    /// 同時に点検開始が走った場合は、どちらか一方が楽観的同時実行制御で 409 になる（詳細設計書 6.2 / 8.2）。
    /// </summary>
    public void MarkScheduleChanged(DateTimeOffset nowUtc)
    {
        EnsureStatus(InspectionStatus.NotStarted, "点検開始後の予定は変更・取消できません。");
        BumpRevision(nowUtc);
    }

    /// <summary>写真の追加・削除など、点検に付随する変更で Revision を進める。</summary>
    public void TouchForChildChange(DateTimeOffset nowUtc)
    {
        EnsureStatus(InspectionStatus.InProgress, "実施中の点検のみ変更できます。");
        BumpRevision(nowUtc);
    }

    public int AbnormalCount => _results.Count(r => r.IsAbnormal);

    private void ValidateItemSet(IReadOnlyCollection<Guid> templateItemIds)
    {
        if (templateItemIds.Count != templateItemIds.Distinct().Count())
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "同じ点検項目が重複して送信されました。");
        }

        var expected = _results.Select(r => r.InspectionTemplateItemId).ToHashSet();
        if (!expected.SetEquals(templateItemIds))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "送信された点検項目がテンプレートと一致しません（全項目を送信してください）。");
        }
    }

    private void EnsureStatus(InspectionStatus required, string message)
    {
        if (Status != required)
        {
            throw new InvalidStateTransitionException(message);
        }
    }

    private void TransitionTo(InspectionStatus next)
    {
        if (!InspectionStatusTransitions.CanTransition(Status, next))
        {
            throw new InvalidStateTransitionException($"{Status} から {next} へは遷移できません。");
        }

        Status = next;
    }

    private void BumpRevision(DateTimeOffset nowUtc)
    {
        Revision++;
        Touch(nowUtc);
    }
}

public sealed class RequiredItemsMissingException : DomainException
{
    public RequiredItemsMissingException(IReadOnlyList<string> itemNames)
        : base(DomainErrorCodes.ValidationFailed, "必須項目が未入力です: " + string.Join("、", itemNames))
    {
        ItemNames = itemNames;
    }

    public IReadOnlyList<string> ItemNames { get; }
}
