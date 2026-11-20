using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Equipments;

namespace FacilityInspection.Application.Masters.Equipments;

public sealed record EquipmentDto(
    Guid Id,
    Guid LocationId,
    string LocationCode,
    string LocationName,
    Guid FactorySiteId,
    string FactorySiteCode,
    string FactorySiteName,
    string EquipmentCode,
    string Name,
    EquipmentType EquipmentType,
    string? Manufacturer,
    string? ModelNumber,
    string? SerialNumber,
    DateOnly? InstalledOn,
    EquipmentStatus Status,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateEquipmentRequest(
    Guid LocationId,
    string EquipmentCode,
    string Name,
    EquipmentType EquipmentType,
    string? Manufacturer,
    string? ModelNumber,
    string? SerialNumber,
    DateOnly? InstalledOn,
    string? Notes);

/// <summary>設備コード・設備種別は変更不可（テンプレート適合・履歴の整合のため）。状態はここで変更する。</summary>
public sealed record UpdateEquipmentRequest(
    Guid LocationId,
    string Name,
    string? Manufacturer,
    string? ModelNumber,
    string? SerialNumber,
    DateOnly? InstalledOn,
    string? Notes,
    EquipmentStatus Status);

public sealed class EquipmentQuery : ListQuery
{
    public Guid? FactorySiteId { get; init; }

    public Guid? LocationId { get; init; }

    public EquipmentType? EquipmentType { get; init; }

    public EquipmentStatus? Status { get; init; }

    /// <summary>設備コード・設備名の部分一致。</summary>
    public string? Q { get; init; }
}
