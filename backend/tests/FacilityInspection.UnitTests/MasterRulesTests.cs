using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Sites;

namespace FacilityInspection.UnitTests;

public class MasterRulesTests
{
    [Fact]
    public void Codes_are_trimmed_and_uppercased()
    {
        var site = new FactorySite(TestData.Id(), "  demo-f1 ", "工場", null, TestData.Now);
        Assert.Equal("DEMO-F1", site.Code);
    }

    [Fact]
    public void Empty_id_is_rejected()
        => Assert.Throws<DomainException>(() => new FactorySite(Guid.Empty, "A", "B", null, TestData.Now));

    [Fact]
    public void Retired_equipment_cannot_change_status()
    {
        var e = new Equipment(TestData.Id(), TestData.Id(), "AC-1", "コンプレッサー", EquipmentType.AirCompressor, TestData.Now);
        e.ChangeStatus(EquipmentStatus.Retired, TestData.Now);
        Assert.Throws<InvalidStateTransitionException>(() => e.ChangeStatus(EquipmentStatus.InService, TestData.Now));
    }

    [Fact]
    public void Published_template_is_locked()
    {
        var t = TestData.PublishedTemplate();
        var ex = Assert.Throws<DomainException>(() =>
            t.AddItem(TestData.Id(), new ItemDefinition("追加", InspectionInputType.Text, null, null, null, 9, false), TestData.Now));
        Assert.Equal(DomainErrorCodes.TemplateLocked, ex.Code);
    }

    [Fact] // DB-09 の前提：新版は別IDで複製され、旧版は不変
    public void Next_version_copies_items_with_new_ids()
    {
        var v1 = TestData.PublishedTemplate();
        var v2 = v1.CreateNextVersion(TestData.Id(), 2, TestData.Id, TestData.Now);

        Assert.Equal(2, v2.Version);
        Assert.Equal(v1.TemplateCode, v2.TemplateCode);
        Assert.False(v2.IsPublished);
        Assert.Equal(v1.Items.Count, v2.Items.Count);
        Assert.Empty(v1.Items.Select(i => i.Id).Intersect(v2.Items.Select(i => i.Id)));
    }

    [Fact]
    public void Non_numeric_items_cannot_have_thresholds()
    {
        var t = new InspectionTemplate(TestData.Id(), "X", "X", EquipmentType.Other, 1, TestData.Now);
        Assert.Throws<DomainException>(() =>
            t.AddItem(TestData.Id(), new ItemDefinition("外観", InspectionInputType.NormalAbnormal, null, 1m, null, 0, true), TestData.Now));
    }

    [Fact]
    public void Minimum_must_not_exceed_maximum()
    {
        var t = new InspectionTemplate(TestData.Id(), "X", "X", EquipmentType.Other, 1, TestData.Now);
        Assert.Throws<DomainException>(() =>
            t.AddItem(TestData.Id(), new ItemDefinition("圧力", InspectionInputType.Numeric, "MPa", 2m, 1m, 0, true), TestData.Now));
    }

    [Fact]
    public void Duplicate_display_order_is_rejected()
    {
        var t = new InspectionTemplate(TestData.Id(), "X", "X", EquipmentType.Other, 1, TestData.Now);
        t.AddItem(TestData.Id(), new ItemDefinition("A", InspectionInputType.Text, null, null, null, 0, false), TestData.Now);
        Assert.Throws<DomainException>(() =>
            t.AddItem(TestData.Id(), new ItemDefinition("B", InspectionInputType.Text, null, null, null, 0, false), TestData.Now));
    }

    [Fact]
    public void Template_without_items_cannot_be_published()
    {
        var t = new InspectionTemplate(TestData.Id(), "X", "X", EquipmentType.Other, 1, TestData.Now);
        Assert.Throws<DomainException>(() => t.Publish(TestData.Now));
    }

    [Fact]
    public void Schedule_in_the_past_is_rejected()
        => Assert.Throws<DomainException>(() => new InspectionSchedule(
            TestData.Id(), TestData.Today.AddDays(-1), TestData.Id(), TestData.Id(), TestData.Id(), null, TestData.Today, TestData.Now));

    [Fact]
    public void Schedule_cannot_be_cancelled_after_start()
    {
        var s = new InspectionSchedule(TestData.Id(), TestData.Today, TestData.Id(), TestData.Id(), TestData.Id(), null, TestData.Today, TestData.Now);
        var ex = Assert.Throws<DomainException>(() => s.Cancel(InspectionStatus.InProgress, TestData.Now));
        Assert.Equal(DomainErrorCodes.ScheduleLocked, ex.Code);

        s.Cancel(InspectionStatus.NotStarted, TestData.Now);
        Assert.True(s.IsCancelled);
    }

    [Fact]
    public void Draft_items_can_be_replaced_and_removed_items_are_returned()
    {
        var t = new InspectionTemplate(TestData.Id(), "X", "X", EquipmentType.Other, 1, TestData.Now);
        var old = t.AddItem(TestData.Id(), new ItemDefinition("A", InspectionInputType.Text, null, null, null, 0, false), TestData.Now);

        var removed = t.ReplaceItems(
            [
                new ItemDefinition("B", InspectionInputType.Text, null, null, null, 0, false),
                new ItemDefinition("C", InspectionInputType.Numeric, "MPa", 0m, 1m, 1, true),
            ],
            TestData.Id,
            TestData.Now);

        Assert.Equal(old.Id, Assert.Single(removed).Id);
        Assert.Equal(2, t.Items.Count);
    }

    [Fact]
    public void Published_template_items_cannot_be_replaced()
    {
        var t = TestData.PublishedTemplate();
        var ex = Assert.Throws<DomainException>(() => t.ReplaceItems([], TestData.Id, TestData.Now));
        Assert.Equal(DomainErrorCodes.TemplateLocked, ex.Code);
    }

    [Fact]
    public void Next_version_must_be_greater()
        => Assert.Throws<DomainException>(() => TestData.PublishedTemplate().CreateNextVersion(TestData.Id(), 1, TestData.Id, TestData.Now));
}
