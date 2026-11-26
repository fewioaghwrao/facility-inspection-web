using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Operators;
using FacilityInspection.Domain.Sites;

namespace FacilityInspection.UnitTests;

/// <summary>
/// 入力値の境界（文字数の上限ちょうど／1文字超過、空白のみ、数値の桁）。
/// 上限値はドメインの定数から取るので、定数を変えたときもテストが追従する。
/// </summary>
public class DomainBoundaryTests
{
    private static string Text(int length) => new('あ', length);

    /// <summary>項目名 → 指定文字数の値でエンティティを作る（または更新する）処理。</summary>
    private static readonly Dictionary<string, (int Max, Action<string> Apply)> Fields = new()
    {
        ["工場コード"] = (FactorySite.CodeMaxLength, v => _ = new FactorySite(TestData.Id(), v, "工場", null, TestData.Now)),
        ["工場名"] = (FactorySite.NameMaxLength, v => _ = new FactorySite(TestData.Id(), "F1", v, null, TestData.Now)),
        ["工場の説明"] = (FactorySite.DescriptionMaxLength, v => _ = new FactorySite(TestData.Id(), "F1", "工場", v, TestData.Now)),
        ["場所コード"] = (Location.CodeMaxLength, v => _ = NewLocation(code: v)),
        ["場所名"] = (Location.NameMaxLength, v => _ = NewLocation(name: v)),
        ["階"] = (Location.FloorMaxLength, v => _ = NewLocation(floor: v)),
        ["場所の説明"] = (Location.DescriptionMaxLength, v => _ = NewLocation(description: v)),
        ["設備コード"] = (Equipment.CodeMaxLength, v => _ = NewEquipment(code: v)),
        ["設備名"] = (Equipment.NameMaxLength, v => _ = NewEquipment(name: v)),
        ["メーカー"] = (Equipment.MakerFieldMaxLength, v => _ = NewEquipment(manufacturer: v)),
        ["設備の備考"] = (Equipment.NotesMaxLength, v => _ = NewEquipment(notes: v)),
        ["表示名"] = (Operator.DisplayNameMaxLength, v => _ = new Operator(TestData.Id(), TestData.Id(), v, TestData.Now)),
        ["テンプレートコード"] = (InspectionTemplate.TemplateCodeMaxLength, v => _ = NewTemplate(code: v)),
        ["テンプレート名"] = (InspectionTemplate.NameMaxLength, v => _ = NewTemplate(name: v)),
        ["項目名"] = (InspectionTemplateItem.ItemNameMaxLength, v => NewTemplate().AddItem(TestData.Id(), Item(name: v), TestData.Now)),
        ["単位"] = (InspectionTemplateItem.UnitMaxLength, v => NewTemplate().AddItem(TestData.Id(), Item(unit: v), TestData.Now)),
        ["予定の備考"] = (InspectionSchedule.NotesMaxLength, v => _ = new InspectionSchedule(
            TestData.Id(), TestData.Today, TestData.Id(), TestData.Id(), TestData.Id(), v, TestData.Today, TestData.Now)),
        ["写真のキャプション"] = (InspectionPhoto.CaptionMaxLength, v => _ = NewPhoto(caption: v)),
    };

    [Theory]
    [InlineData("工場コード")]
    [InlineData("工場名")]
    [InlineData("工場の説明")]
    [InlineData("場所コード")]
    [InlineData("場所名")]
    [InlineData("階")]
    [InlineData("場所の説明")]
    [InlineData("設備コード")]
    [InlineData("設備名")]
    [InlineData("メーカー")]
    [InlineData("設備の備考")]
    [InlineData("表示名")]
    [InlineData("テンプレートコード")]
    [InlineData("テンプレート名")]
    [InlineData("項目名")]
    [InlineData("単位")]
    [InlineData("予定の備考")]
    [InlineData("写真のキャプション")]
    public void Text_up_to_the_limit_is_accepted_and_one_more_is_rejected(string field)
    {
        var (max, apply) = Fields[field];
        apply(Text(max));

        var ex = Assert.Throws<DomainException>(() => apply(Text(max + 1)));
        Assert.Equal(DomainErrorCodes.ValidationFailed, ex.Code);
    }

    [Fact]
    public void Surrounding_spaces_do_not_count_toward_the_limit()
    {
        var site = new FactorySite(TestData.Id(), "F1", "  " + Text(FactorySite.NameMaxLength) + "  ", null, TestData.Now);
        Assert.Equal(FactorySite.NameMaxLength, site.Name.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Required_text_rejects_blank(string blank)
    {
        Assert.Throws<DomainException>(() => new FactorySite(TestData.Id(), "F1", blank, null, TestData.Now));
        Assert.Throws<DomainException>(() => new FactorySite(TestData.Id(), blank, "工場", null, TestData.Now));
        Assert.Throws<DomainException>(() => new Operator(TestData.Id(), TestData.Id(), blank, TestData.Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Optional_text_treats_blank_as_null(string blank)
    {
        var location = NewLocation(floor: blank, description: blank);
        Assert.Null(location.Floor);
        Assert.Null(location.Description);
    }

    [Fact]
    public void Schedule_today_is_allowed_and_yesterday_is_rejected()
    {
        var today = new InspectionSchedule(TestData.Id(), TestData.Today, TestData.Id(), TestData.Id(), TestData.Id(), null, TestData.Today, TestData.Now);
        Assert.Equal(TestData.Today, today.ScheduledDate);

        Assert.Throws<DomainException>(() => new InspectionSchedule(
            TestData.Id(), TestData.Today.AddDays(-1), TestData.Id(), TestData.Id(), TestData.Id(), null, TestData.Today, TestData.Now));
    }

    [Fact]
    public void Threshold_minimum_equal_to_maximum_is_allowed()
    {
        var template = NewTemplate();
        var item = template.AddItem(TestData.Id(), Item(min: 1.5m, max: 1.5m), TestData.Now);
        Assert.Equal(item.MinimumValue, item.MaximumValue);
    }

    [Theory]
    [InlineData(-1)]
    public void Negative_display_order_is_rejected(int order)
        => Assert.Throws<DomainException>(() => NewTemplate().AddItem(TestData.Id(), Item(order: order), TestData.Now));

    [Fact]
    public void Undefined_enum_values_are_rejected()
    {
        Assert.Throws<DomainException>(() => NewEquipment(type: (EquipmentType)12345));
        Assert.Throws<DomainException>(() => NewTemplate().AddItem(
            TestData.Id(), new ItemDefinition("x", (InspectionInputType)999, null, null, null, 0, true), TestData.Now));
    }

    [Theory]
    [InlineData("99999999999999.9999", true)] // numeric(18,4) の最大値
    [InlineData("-99999999999999.9999", true)]
    [InlineData("100000000000000", false)] // 整数部15桁
    [InlineData("0.1234", true)]
    [InlineData("0.12345", false)] // 小数部5桁
    [InlineData("0.12340", true)] // 末尾の0は桁に数えない
    public void Numeric_values_must_fit_numeric_18_4(string value, bool fits)
    {
        var number = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        if (fits)
        {
            Assert.Equal(decimal.Round(number, 4), DecimalRules.EnsureFits(number, "値"));
        }
        else
        {
            Assert.Throws<DomainException>(() => DecimalRules.EnsureFits(number, "値"));
        }
    }

    [Fact]
    public void Result_text_and_comment_limits()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        var items = template.ActiveItems.ToList();
        List<ResultInput> With(string? text, string? comment) =>
        [
            new(items[0].Id, true, null, null, comment),
            new(items[1].Id, null, 0.7m, null, null),
            new(items[2].Id, true, null, null, null),
            new(items[3].Id, null, null, text, null),
        ];

        inspection.SaveDraft(With(Text(InspectionResult.TextMaxLength), Text(InspectionResult.CommentMaxLength)), TestData.Now);

        Assert.Throws<DomainException>(() => inspection.SaveDraft(With(Text(InspectionResult.TextMaxLength + 1), null), TestData.Now));
        Assert.Throws<DomainException>(() => inspection.SaveDraft(With(null, Text(InspectionResult.CommentMaxLength + 1)), TestData.Now));
    }

    private static Location NewLocation(string code = "L1", string name = "場所", string? floor = null, string? description = null)
        => new(TestData.Id(), TestData.Id(), code, name, floor, description, TestData.Now);

    private static Equipment NewEquipment(
        string code = "E1",
        string name = "設備",
        EquipmentType type = EquipmentType.AirCompressor,
        string? manufacturer = null,
        string? notes = null)
        => new(TestData.Id(), TestData.Id(), code, name, type, TestData.Now, manufacturer, notes: notes);

    private static InspectionTemplate NewTemplate(string code = "T1", string name = "点検票")
        => new(TestData.Id(), code, name, EquipmentType.AirCompressor, 1, TestData.Now);

    private static ItemDefinition Item(string name = "項目", string? unit = "MPa", decimal? min = null, decimal? max = null, int order = 0)
        => new(name, InspectionInputType.Numeric, unit, min, max, order, true);

    private static InspectionPhoto NewPhoto(string? caption)
    {
        var (inspection, _, _) = TestData.StartedInspection();
        return new InspectionPhoto(
            TestData.Id(), inspection.Id, inspection.Results.First().Id, "key", "a.jpg", "image/jpeg", 10, new string('0', 64), caption, 0, TestData.Now, TestData.Now);
    }
}
