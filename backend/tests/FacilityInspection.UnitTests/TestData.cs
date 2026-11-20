using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;

namespace FacilityInspection.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 11, 21, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 11, 21);

    public static Guid Id() => Guid.NewGuid();

    /// <summary>正常異常(必須)・数値0.6～0.8(必須)・実施(必須)・テキスト(任意) の公開済みテンプレート。</summary>
    public static InspectionTemplate PublishedTemplate()
    {
        var t = new InspectionTemplate(Id(), "air-compressor-daily", "エアコンプレッサー日常点検", EquipmentType.AirCompressor, 1, Now);
        t.AddItem(Id(), new ItemDefinition("外観", InspectionInputType.NormalAbnormal, null, null, null, 0, true), Now);
        t.AddItem(Id(), new ItemDefinition("吐出圧力", InspectionInputType.Numeric, "MPa", 0.60m, 0.80m, 1, true), Now);
        t.AddItem(Id(), new ItemDefinition("ドレン排出", InspectionInputType.DoneNotDone, null, null, null, 2, true), Now);
        t.AddItem(Id(), new ItemDefinition("特記事項", InspectionInputType.Text, null, null, null, 3, false), Now);
        t.Publish(Now);
        return t;
    }

    public static (Inspection Inspection, InspectionTemplate Template, Guid OperatorId) StartedInspection()
    {
        var template = PublishedTemplate();
        var inspection = new Inspection(Id(), Id(), Now);
        var operatorId = Id();
        inspection.StartOrResume(operatorId, template.Items, Id, Now);
        return (inspection, template, operatorId);
    }

    public static List<ResultInput> AllFilled(InspectionTemplate template, decimal pressure = 0.7m, bool appearance = true)
    {
        var items = template.ActiveItems.ToList();
        return
        [
            new(items[0].Id, appearance, null, null, null),
            new(items[1].Id, null, pressure, null, null),
            new(items[2].Id, true, null, null, null),
            new(items[3].Id, null, null, "特になし", null),
        ];
    }

    public static List<ResultInput> AllEmpty(InspectionTemplate template)
        => template.ActiveItems.Select(i => new ResultInput(i.Id, null, null, null, null)).ToList();
}
