using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.Equipments;

public sealed class Equipment : EntityBase
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 100;
    public const int MakerFieldMaxLength = 100;
    public const int NotesMaxLength = 1000;

    private Equipment()
    {
        EquipmentCode = null!;
        Name = null!;
    }

    public Equipment(
        Guid id,
        Guid locationId,
        string equipmentCode,
        string name,
        EquipmentType equipmentType,
        DateTimeOffset nowUtc,
        string? manufacturer = null,
        string? modelNumber = null,
        string? serialNumber = null,
        DateOnly? installedOn = null,
        string? notes = null)
        : base(id, nowUtc)
    {
        LocationId = Guard.NotEmpty(locationId, nameof(LocationId));
        EquipmentCode = Guard.Code(equipmentCode, CodeMaxLength, "設備コード");
        Name = Guard.Required(name, NameMaxLength, "設備名");
        EquipmentType = Guard.Defined(equipmentType, "設備種別");
        Manufacturer = Guard.Optional(manufacturer, MakerFieldMaxLength, "メーカー");
        ModelNumber = Guard.Optional(modelNumber, MakerFieldMaxLength, "型式");
        SerialNumber = Guard.Optional(serialNumber, MakerFieldMaxLength, "製造番号");
        InstalledOn = installedOn;
        Notes = Guard.Optional(notes, NotesMaxLength, "備考");
        Status = EquipmentStatus.InService;
    }

    public Guid LocationId { get; private set; }

    public string EquipmentCode { get; private set; }

    public string Name { get; private set; }

    public EquipmentType EquipmentType { get; private set; }

    public string? Manufacturer { get; private set; }

    public string? ModelNumber { get; private set; }

    public string? SerialNumber { get; private set; }

    public DateOnly? InstalledOn { get; private set; }

    public EquipmentStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public bool IsSchedulable => Status == EquipmentStatus.InService;

    public void UpdateDetails(
        Guid locationId,
        string name,
        string? manufacturer,
        string? modelNumber,
        string? serialNumber,
        DateOnly? installedOn,
        string? notes,
        DateTimeOffset nowUtc)
    {
        LocationId = Guard.NotEmpty(locationId, nameof(LocationId));
        Name = Guard.Required(name, NameMaxLength, "設備名");
        Manufacturer = Guard.Optional(manufacturer, MakerFieldMaxLength, "メーカー");
        ModelNumber = Guard.Optional(modelNumber, MakerFieldMaxLength, "型式");
        SerialNumber = Guard.Optional(serialNumber, MakerFieldMaxLength, "製造番号");
        InstalledOn = installedOn;
        Notes = Guard.Optional(notes, NotesMaxLength, "備考");
        Touch(nowUtc);
    }

    /// <summary>Retired からは通常状態へ戻せない（詳細設計書 3.3）。</summary>
    public void ChangeStatus(EquipmentStatus newStatus, DateTimeOffset nowUtc)
    {
        Guard.Defined(newStatus, "設備状態");
        if (Status == newStatus)
        {
            return;
        }

        if (Status == EquipmentStatus.Retired)
        {
            throw new InvalidStateTransitionException("廃止済みの設備は状態を変更できません。");
        }

        Status = newStatus;
        Touch(nowUtc);
    }
}
