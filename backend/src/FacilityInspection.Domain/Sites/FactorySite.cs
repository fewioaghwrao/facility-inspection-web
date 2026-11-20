using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.Sites;

public sealed class FactorySite : EntityBase
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    private FactorySite()
    {
        Code = null!;
        Name = null!;
    }

    public FactorySite(Guid id, string code, string name, string? description, DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        Code = Guard.Code(code, CodeMaxLength, "工場コード");
        Name = Guard.Required(name, NameMaxLength, "工場名");
        Description = Guard.Optional(description, DescriptionMaxLength, "説明");
        IsActive = true;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string name, string? description, DateTimeOffset nowUtc)
    {
        Name = Guard.Required(name, NameMaxLength, "工場名");
        Description = Guard.Optional(description, DescriptionMaxLength, "説明");
        Touch(nowUtc);
    }

    public void SetActive(bool isActive, DateTimeOffset nowUtc)
    {
        IsActive = isActive;
        Touch(nowUtc);
    }
}
