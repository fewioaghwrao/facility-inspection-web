using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.Inspections;

/// <summary>
/// 点検予定。設備の稼働状態・テンプレート適合・担当者の有効性など、他集約にまたがる検証は Application で行う。
/// </summary>
public sealed class InspectionSchedule : EntityBase
{
    public const int NotesMaxLength = 500;

    private InspectionSchedule()
    {
    }

    public InspectionSchedule(
        Guid id,
        DateOnly scheduledDate,
        Guid equipmentId,
        Guid inspectionTemplateId,
        Guid assignedOperatorId,
        string? notes,
        DateOnly todayInBusinessZone,
        DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        SetCore(scheduledDate, equipmentId, inspectionTemplateId, assignedOperatorId, notes, todayInBusinessZone);
    }

    public DateOnly ScheduledDate { get; private set; }

    public Guid EquipmentId { get; private set; }

    public Guid InspectionTemplateId { get; private set; }

    public Guid AssignedOperatorId { get; private set; }

    public string? Notes { get; private set; }

    public bool IsCancelled { get; private set; }

    /// <param name="currentInspectionStatus">紐づく点検の状態（実績欠損の移行データは null）。</param>
    public void Update(
        DateOnly scheduledDate,
        Guid equipmentId,
        Guid inspectionTemplateId,
        Guid assignedOperatorId,
        string? notes,
        InspectionStatus? currentInspectionStatus,
        DateOnly todayInBusinessZone,
        DateTimeOffset nowUtc)
    {
        EnsureModifiable(currentInspectionStatus);
        SetCore(scheduledDate, equipmentId, inspectionTemplateId, assignedOperatorId, notes, todayInBusinessZone);
        Touch(nowUtc);
    }

    public void Cancel(InspectionStatus? currentInspectionStatus, DateTimeOffset nowUtc)
    {
        EnsureModifiable(currentInspectionStatus);
        IsCancelled = true;
        Touch(nowUtc);
    }

    private void EnsureModifiable(InspectionStatus? currentInspectionStatus)
    {
        if (IsCancelled)
        {
            throw new DomainException(DomainErrorCodes.ScheduleLocked, "取消済みの予定は変更できません。");
        }

        if (currentInspectionStatus is not null and not InspectionStatus.NotStarted)
        {
            throw new DomainException(DomainErrorCodes.ScheduleLocked, "点検開始後の予定は変更・取消できません。");
        }
    }

    private void SetCore(
        DateOnly scheduledDate,
        Guid equipmentId,
        Guid inspectionTemplateId,
        Guid assignedOperatorId,
        string? notes,
        DateOnly todayInBusinessZone)
    {
        if (scheduledDate < todayInBusinessZone)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "予定日は当日以降を指定してください。");
        }

        ScheduledDate = scheduledDate;
        EquipmentId = Guard.NotEmpty(equipmentId, nameof(EquipmentId));
        InspectionTemplateId = Guard.NotEmpty(inspectionTemplateId, nameof(InspectionTemplateId));
        AssignedOperatorId = Guard.NotEmpty(assignedOperatorId, nameof(AssignedOperatorId));
        Notes = Guard.Optional(notes, NotesMaxLength, "備考");
    }
}
