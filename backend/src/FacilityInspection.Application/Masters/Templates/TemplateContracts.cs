using FacilityInspection.Application.Common;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.InspectionTemplates;

namespace FacilityInspection.Application.Masters.Templates;

public sealed record TemplateSummaryDto(
    Guid Id,
    string TemplateCode,
    string Name,
    EquipmentType EquipmentType,
    int Version,
    bool IsActive,
    bool IsPublished,
    DateTimeOffset? PublishedAtUtc,
    int ItemCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record TemplateDetailDto(
    Guid Id,
    string TemplateCode,
    string Name,
    EquipmentType EquipmentType,
    int Version,
    bool IsActive,
    bool IsPublished,
    DateTimeOffset? PublishedAtUtc,
    IReadOnlyList<TemplateItemDto> Items,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record TemplateItemDto(
    Guid Id,
    string ItemName,
    InspectionInputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    int DisplayOrder,
    bool IsRequired,
    bool IsActive,
    string? Description);

/// <summary>点検項目の入力。Numeric 以外では Unit・閾値を指定しない。</summary>
public sealed record TemplateItemInput(
    string ItemName,
    InspectionInputType InputType,
    string? Unit,
    decimal? MinimumValue,
    decimal? MaximumValue,
    int DisplayOrder,
    bool IsRequired,
    bool IsActive = true,
    string? Description = null)
{
    internal ItemDefinition ToDefinition()
        => new(ItemName, InputType, Unit, MinimumValue, MaximumValue, DisplayOrder, IsRequired, IsActive, Description);
}

/// <summary>新しい系列（Version 1 の未公開ドラフト）を作る。</summary>
public sealed record CreateTemplateRequest(
    string TemplateCode,
    string Name,
    EquipmentType EquipmentType,
    IReadOnlyList<TemplateItemInput>? Items);

/// <summary>未公開ドラフトの名称・項目を丸ごと置き換える。</summary>
public sealed record UpdateTemplateDraftRequest(string Name, IReadOnlyList<TemplateItemInput> Items);

/// <param name="Activate">公開と同時に有効版へ切り替える（同系列の旧版は無効化）。</param>
public sealed record PublishTemplateRequest(bool Activate = true);

public sealed class TemplateQuery : ListQuery
{
    /// <summary>テンプレートコード・名称の部分一致。</summary>
    public string? Q { get; init; }

    public string? TemplateCode { get; init; }

    public EquipmentType? EquipmentType { get; init; }

    /// <summary>true のとき有効版のみ。</summary>
    public bool ActiveOnly { get; init; }

    /// <summary>true のとき各系列の最新版のみ。</summary>
    public bool LatestOnly { get; init; }
}
