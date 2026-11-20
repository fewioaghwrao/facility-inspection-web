using FacilityInspection.Application.Common;

namespace FacilityInspection.Application.Masters.Locations;

public sealed record LocationDto(
    Guid Id,
    Guid FactorySiteId,
    string FactorySiteCode,
    string FactorySiteName,
    string Code,
    string Name,
    string? Floor,
    string? Description,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateLocationRequest(Guid FactorySiteId, string Code, string Name, string? Floor, string? Description);

/// <summary>所属工場・コードは変更不可（設備・予定の参照整合を保つため）。</summary>
public sealed record UpdateLocationRequest(string Name, string? Floor, string? Description);

public sealed class LocationQuery : ListQuery
{
    public Guid? FactorySiteId { get; init; }

    public string? Q { get; init; }

    public bool IncludeInactive { get; init; }
}
