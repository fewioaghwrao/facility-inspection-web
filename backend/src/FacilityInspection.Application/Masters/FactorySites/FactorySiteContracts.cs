using FacilityInspection.Application.Common;

namespace FacilityInspection.Application.Masters.FactorySites;

public sealed record FactorySiteDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateFactorySiteRequest(string Code, string Name, string? Description);

public sealed record UpdateFactorySiteRequest(string Name, string? Description);

public sealed class FactorySiteQuery : ListQuery
{
    /// <summary>コード・名称の部分一致。</summary>
    public string? Q { get; init; }

    public bool IncludeInactive { get; init; }
}
