using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.Equipments;

namespace FacilityInspection.Domain.InspectionTemplates;

/// <summary>
/// 点検票。TemplateCode＋Version で識別し、公開（PublishedAtUtc 設定）後は項目・判定基準を変更しない。
/// 変更は <see cref="CreateNextVersion"/> で新しい版を作る（詳細設計書 4.7 / 6.8）。
/// </summary>
public sealed class InspectionTemplate : EntityBase
{
    public const int TemplateCodeMaxLength = 50;
    public const int NameMaxLength = 100;

    private readonly List<InspectionTemplateItem> _items = [];

    private InspectionTemplate()
    {
        TemplateCode = null!;
        Name = null!;
    }

    public InspectionTemplate(
        Guid id,
        string templateCode,
        string name,
        EquipmentType equipmentType,
        int version,
        DateTimeOffset nowUtc)
        : base(id, nowUtc)
    {
        TemplateCode = Guard.Code(templateCode, TemplateCodeMaxLength, "テンプレートコード");
        Name = Guard.Required(name, NameMaxLength, "テンプレート名");
        EquipmentType = Guard.Defined(equipmentType, "設備種別");
        if (version < 1)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "バージョンは1以上です。");
        }

        Version = version;
        IsActive = false;
    }

    public string TemplateCode { get; private set; }

    public string Name { get; private set; }

    public EquipmentType EquipmentType { get; private set; }

    public int Version { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset? PublishedAtUtc { get; private set; }

    public bool IsPublished => PublishedAtUtc is not null;

    public IReadOnlyCollection<InspectionTemplateItem> Items => _items.AsReadOnly();

    public IEnumerable<InspectionTemplateItem> ActiveItems =>
        _items.Where(i => i.IsActive).OrderBy(i => i.DisplayOrder);

    public InspectionTemplateItem AddItem(Guid itemId, ItemDefinition definition, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        if (_items.Any(i => i.DisplayOrder == definition.DisplayOrder))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"表示順 {definition.DisplayOrder} は既に使われています。");
        }

        var item = new InspectionTemplateItem(itemId, Id, definition, nowUtc);
        _items.Add(item);
        Touch(nowUtc);
        return item;
    }

    public void UpdateItem(Guid itemId, ItemDefinition definition, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var item = _items.SingleOrDefault(i => i.Id == itemId)
            ?? throw new DomainException(DomainErrorCodes.ValidationFailed, "項目が見つかりません。");
        if (_items.Any(i => i.Id != itemId && i.DisplayOrder == definition.DisplayOrder))
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"表示順 {definition.DisplayOrder} は既に使われています。");
        }

        item.Update(definition, nowUtc);
        Touch(nowUtc);
    }

    public void Rename(string name, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        Name = Guard.Required(name, NameMaxLength, "テンプレート名");
        Touch(nowUtc);
    }

    /// <summary>利用開始。以後、項目と判定基準は不変。</summary>
    public void Publish(DateTimeOffset nowUtc)
    {
        if (IsPublished)
        {
            return;
        }

        if (!ActiveItems.Any())
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "有効な点検項目が1件以上必要です。");
        }

        PublishedAtUtc = Guard.Utc(nowUtc);
        Touch(nowUtc);
    }

    /// <summary>
    /// 有効化。同じ TemplateCode の他の版を無効化するのは呼び出し側（Application）の責務で、
    /// DB の部分UNIQUE (template_code WHERE is_active) が最終保証する。
    /// </summary>
    public void Activate(DateTimeOffset nowUtc)
    {
        if (!IsPublished)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "公開前のテンプレートは有効化できません。");
        }

        IsActive = true;
        Touch(nowUtc);
    }

    public void Deactivate(DateTimeOffset nowUtc)
    {
        IsActive = false;
        Touch(nowUtc);
    }

    /// <summary>
    /// 未公開ドラフトの項目を丸ごと置き換える。取り除いた項目を返すので、呼び出し側で永続化から削除する。
    /// （ドラフトは予定・結果から参照されないため、置き換えても履歴に影響しない）
    /// </summary>
    public IReadOnlyList<InspectionTemplateItem> ReplaceItems(
        IReadOnlyList<ItemDefinition> definitions,
        Func<Guid> newItemId,
        DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var duplicated = definitions.GroupBy(d => d.DisplayOrder).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicated.Count > 0)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, $"表示順 {string.Join(", ", duplicated)} が重複しています。");
        }

        var removed = _items.ToList();
        _items.Clear();
        foreach (var definition in definitions)
        {
            _items.Add(new InspectionTemplateItem(newItemId(), Id, definition, nowUtc));
        }

        Touch(nowUtc);
        return removed;
    }

    /// <summary>同じ系列の新しい版（未公開ドラフト）を複製する。</summary>
    /// <param name="newVersion">系列内の最大 Version + 1（呼び出し側が DB から求める）。</param>
    public InspectionTemplate CreateNextVersion(Guid newTemplateId, int newVersion, Func<Guid> newItemId, DateTimeOffset nowUtc)
    {
        if (newVersion <= Version)
        {
            throw new DomainException(DomainErrorCodes.ValidationFailed, "新しいバージョンは元のバージョンより大きくしてください。");
        }

        var next = new InspectionTemplate(newTemplateId, TemplateCode, Name, EquipmentType, newVersion, nowUtc);
        foreach (var item in _items.OrderBy(i => i.DisplayOrder))
        {
            next.AddItem(newItemId(), item.ToDefinition(), nowUtc);
        }

        return next;
    }

    private void EnsureEditable()
    {
        if (IsPublished)
        {
            throw new DomainException(DomainErrorCodes.TemplateLocked, "公開済みのテンプレートは変更できません。新しいバージョンを作成してください。");
        }
    }
}
