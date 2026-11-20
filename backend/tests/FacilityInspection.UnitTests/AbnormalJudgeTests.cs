using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;

namespace FacilityInspection.UnitTests;

public class AbnormalJudgeTests
{
    [Theory] // D-04：下限未満・下限同値・上限同値・上限超
    [InlineData("0.59", true)]
    [InlineData("0.60", false)]
    [InlineData("0.80", false)]
    [InlineData("0.81", true)]
    public void Numeric_threshold_boundaries(string value, bool abnormal)
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template, pressure: decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)), TestData.Now);
        Assert.Equal(abnormal, inspection.Results.Single(r => r.ItemName == "吐出圧力").IsAbnormal);
    }

    [Fact] // D-05
    public void False_check_value_is_abnormal()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template, appearance: false), TestData.Now);
        Assert.True(inspection.Results.Single(r => r.ItemName == "外観").IsAbnormal);
        Assert.Equal(1, inspection.AbnormalCount);
    }

    [Fact] // D-06
    public void Text_is_never_auto_abnormal()
        => Assert.False(AbnormalJudge.IsAbnormal(InspectionInputType.Text, null, null, null, null));

    [Fact]
    public void Abnormal_values_still_complete()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template, pressure: 1.5m, appearance: false), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        Assert.Equal(InspectionStatus.Completed, inspection.Status);
        Assert.Equal(2, inspection.AbnormalCount);
    }

    [Fact] // D-09
    public void Mixed_value_types_are_rejected()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        var inputs = TestData.AllFilled(template);
        inputs[1] = inputs[1] with { CheckValue = true };
        Assert.Throws<DomainException>(() => inspection.SaveDraft(inputs, TestData.Now));

        inputs = TestData.AllFilled(template);
        inputs[0] = inputs[0] with { TextValue = "OK" };
        Assert.Throws<DomainException>(() => inspection.SaveDraft(inputs, TestData.Now));
    }

    [Fact]
    public void Numeric_over_scale_is_rejected()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        Assert.Throws<DomainException>(() => inspection.SaveDraft(TestData.AllFilled(template, pressure: 0.70001m), TestData.Now));
    }
}
