using FacilityInspection.Domain.Common;

namespace FacilityInspection.Domain.InspectionTemplates;

public sealed class InspectionTemplateItem : EntityBase
{
    public const int ItemNameMaxLength = 150;
    public const int UnitMaxLength = 20;
    public const int DescriptionMaxLength = 500;

    private InspectionTemplateItem()
    {
        ItemName = null!;
    }

    internal InspectionTemplateItem(
        Guid id,
        Guid inspectionTemplateId,
        ItemDefinition definition,
        DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        InspectionTemplateId = Guard.NotEmpty(inspectionTemplateId, nameof(InspectionTemplateId));
        ItemName = null!;
        Apply(definition);
    }

    public Guid InspectionTemplateId { get; private set; }

    public string ItemName { get; private set; }

    public InspectionInputType InputType { get; private set; }

    public string? Unit { get; private set; }

    public decimal? MinimumValue { get; private set; }

    public decimal? MaximumValue { get; private set; }

    public int DisplayOrder { get; private set; }

    public bool IsRequired { get; private set; }

    public bool IsActive { get; private set; }

    public string? Description { get; private set; }

    internal ItemDefinition ToDefinition() => new(
        ItemName, InputType, Unit, MinimumValue, MaximumValue, DisplayOrder, IsRequired, IsActive, Description);

    internal void Update(ItemDefinition definition, DateTimeOffset nowUtc)
    {
        Apply(definition);
        Touch(nowUtc);
    }

    private void Apply(ItemDefinition d)
    {
        ItemName = Guard.Required(d.ItemName, ItemNameMaxLength, "項目名");
        InputType = Guard.Defined(d.InputType, "入力種別");
        DisplayOrder = Guard.NonNegative(d.DisplayOrder, "表示順");
        IsRequired = d.IsRequired;
        IsActive = d.IsActive;
        Description = Guard.Optional(d.Description, DescriptionMaxLength, "説明");

        if (InputType == InspectionInputType.Numeric)
        {
            Unit = Guard.Optional(d.Unit, UnitMaxLength, "単位");
            MinimumValue = DecimalRules.EnsureFits(d.MinimumValue, "下限値");
            MaximumValue = DecimalRules.EnsureFits(d.MaximumValue, "上限値");
            if (MinimumValue > MaximumValue)
            {
                throw new DomainException(DomainErrorCodes.ValidationFailed, "下限値は上限値以下にしてください。");
            }
        }
        else
        {
            // 非Numericに閾値・単位を保存しない（詳細設計書 4.8）
            if (d.MinimumValue is not null || d.MaximumValue is not null || !string.IsNullOrWhiteSpace(d.Unit))
            {
                throw new DomainException(DomainErrorCodes.ValidationFailed, "数値以外の項目に単位・閾値は設定できません。");
            }

            Unit = null;
            MinimumValue = null;
            MaximumValue = null;
        }
    }
}

/// <summary>テンプレート項目の入力値。</summary>
public sealed record ItemDefinition(
    string ItemName,
    InspectionInputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    int DisplayOrder,
    bool IsRequired,
    bool IsActive = true,
    string? Description = null);
