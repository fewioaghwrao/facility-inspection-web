using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.Locations;

public sealed class Location : EntityBase
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 100;
    public const int FloorMaxLength = 20;
    public const int DescriptionMaxLength = 500;

    private Location()
    {
        Code = null!;
        Name = null!;
    }

    public Location(
        Guid id,
        Guid factorySiteId,
        string code,
        string name,
        string? floor,
        string? description,
        DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        FactorySiteId = Guard.NotEmpty(factorySiteId, nameof(FactorySiteId));
        Code = Guard.Code(code, CodeMaxLength, "場所コード");
        Name = Guard.Required(name, NameMaxLength, "場所名");
        Floor = Guard.Optional(floor, FloorMaxLength, "階");
        Description = Guard.Optional(description, DescriptionMaxLength, "説明");
        IsActive = true;
    }

    public Guid FactorySiteId { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string? Floor { get; private set; }

    public string? Description { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string name, string? floor, string? description, DateTimeOffset nowUtc)
    {
        Name = Guard.Required(name, NameMaxLength, "場所名");
        Floor = Guard.Optional(floor, FloorMaxLength, "階");
        Description = Guard.Optional(description, DescriptionMaxLength, "説明");
        Touch(nowUtc);
    }

    public void SetActive(bool isActive, DateTimeOffset nowUtc)
    {
        IsActive = isActive;
        Touch(nowUtc);
    }
}
