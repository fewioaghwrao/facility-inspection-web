using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;

namespace FacilityInspection.Client.Tests;

public class JudgeTests
{
    [Theory]
    [InlineData("0.72", true, 0.72)]
    [InlineData("０．７２", true, 0.72)]
    [InlineData("－１", true, -1)]
    [InlineData("1,234.5", true, 1234.5)]
    [InlineData(" 12 ", true, 12)]
    [InlineData("1.", false, 0)]
    [InlineData("abc", false, 0)]
    [InlineData("1e3", false, 0)]
    public void ParseNumericInput(string text, bool valid, double expected)
    {
        var r = Judge.ParseNumericInput(text);
        Assert.Equal(valid, r.IsValid);
        if (valid)
        {
            Assert.Equal((decimal)expected, r.Value);
        }
    }

    [Fact]
    public void ParseNumericInput_Empty_IsValidNull()
    {
        var r = Judge.ParseNumericInput("  ");
        Assert.True(r.IsValid);
        Assert.Null(r.Value);
    }

    [Theory]
    [InlineData(0.6, false)] // 境界値は正常
    [InlineData(0.8, false)]
    [InlineData(0.59, true)]
    [InlineData(0.81, true)]
    public void PreviewAbnormal_Numeric(double value, bool abnormal)
        => Assert.Equal(abnormal, Judge.PreviewAbnormal(InputType.Numeric, null, (decimal)value, 0.6m, 0.8m));

    [Fact]
    public void PreviewAbnormal_Check()
    {
        Assert.True(Judge.PreviewAbnormal(InputType.NormalAbnormal, false, null, null, null));
        Assert.False(Judge.PreviewAbnormal(InputType.DoneNotDone, true, null, null, null));
        Assert.False(Judge.PreviewAbnormal(InputType.DoneNotDone, null, null, null, null));
        Assert.False(Judge.PreviewAbnormal(InputType.Text, false, null, null, null));
    }

    [Fact]
    public void Gauge_PutsRangeInsideWithMargin()
    {
        var g = Judge.Gauge(0.7, 0.6, 0.8);
        Assert.InRange(g.Low, 0.15, 0.18);
        Assert.InRange(g.High, 0.82, 0.85);
        Assert.InRange(g.Position, 0.49, 0.51);
        Assert.Equal(1, Judge.Gauge(100, 0.6, 0.8).Position);
    }
}

public class FormatTests
{
    [Fact]
    public void DateJa() => Assert.Equal("11月23日（月）", Format.DateJa(new DateOnly(2026, 11, 23)));

    [Fact]
    public void DateTimeJa_ConvertsUtcToTokyo()
        => Assert.Equal("12/15 07:03", Format.DateTimeJa(new DateTimeOffset(2026, 12, 14, 22, 3, 0, TimeSpan.Zero)));

    [Fact]
    public void TodayInBusinessZone_UsesTokyo()
        => Assert.Equal(new DateOnly(2026, 12, 15), Format.TodayInBusinessZone(new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Number()
    {
        Assert.Equal("1,234.5 MPa", Format.Number(1234.5m, "MPa"));
        Assert.Equal("0.72", Format.Number(0.7200m));
        Assert.Equal("—", Format.Number(null));
    }

    [Fact]
    public void Range()
    {
        Assert.Equal("0.6～0.8 MPa", Format.Range(0.6m, 0.8m, "MPa"));
        Assert.Equal("10 ℃ 以上", Format.Range(10m, null, "℃"));
        Assert.Equal("5 以下", Format.Range(null, 5m, null));
        Assert.Null(Format.Range(null, null, "A"));
    }
}

public class InspectionValuesTests
{
    private static InspectionResult Result(InputType type, bool required = true, decimal? numeric = null, bool? check = null, string? text = null)
        => new(Guid.NewGuid(), Guid.NewGuid(), 0, $"項目{type}", type, null, null, null, required, check, numeric, text, false, null, []);

    [Fact]
    public void BuildDraftItems_SendsOnlyValuesOfTheInputType()
    {
        var numeric = Result(InputType.Numeric);
        var check = Result(InputType.NormalAbnormal);
        var values = new Dictionary<Guid, ItemValue>
        {
            [numeric.TemplateItemId] = new(true, "０．５", "x", " c "),
            [check.TemplateItemId] = new(false, "9", "y", ""),
        };
        var built = InspectionValues.BuildDraftItems([numeric, check], values);
        Assert.True(built.Ok);
        Assert.Equal(new DraftItem(numeric.TemplateItemId, null, 0.5m, null, "c"), built.Items![0]);
        Assert.Equal(new DraftItem(check.TemplateItemId, false, null, null, null), built.Items![1]);
    }

    [Fact]
    public void BuildDraftItems_StopsOnInvalidNumber()
    {
        var numeric = Result(InputType.Numeric);
        var built = InspectionValues.BuildDraftItems([numeric], new Dictionary<Guid, ItemValue> { [numeric.TemplateItemId] = ItemValue.Empty with { Numeric = "1..2" } });
        Assert.False(built.Ok);
        Assert.True(built.Invalid.ContainsKey(numeric.TemplateItemId));
    }

    [Fact]
    public void MissingRequired()
    {
        var a = Result(InputType.Text);
        var b = Result(InputType.DoneNotDone, required: false);
        var values = new Dictionary<Guid, ItemValue> { [a.TemplateItemId] = ItemValue.Empty with { Text = "  " }, [b.TemplateItemId] = ItemValue.Empty };
        Assert.Equal(new[] { a.ItemName }, InspectionValues.MissingRequired([a, b], values));
    }

    [Fact]
    public void Same_IgnoresSurroundingSpaces()
    {
        var id = Guid.NewGuid();
        Assert.True(InspectionValues.Same(
            new Dictionary<Guid, ItemValue> { [id] = new(null, "1 ", "", "") },
            new Dictionary<Guid, ItemValue> { [id] = new(null, "1", "", "") }));
        Assert.False(InspectionValues.Same(
            new Dictionary<Guid, ItemValue> { [id] = new(true, "", "", "") },
            new Dictionary<Guid, ItemValue> { [id] = new(null, "", "", "") }));
    }

    [Fact]
    public void FromResults_FormatsNumberWithoutGrouping()
    {
        var r = Result(InputType.Numeric, numeric: 1234.50m);
        Assert.Equal("1234.5", InspectionValues.FromResults([r])[r.TemplateItemId].Numeric);
    }
}

public class TemplateRowsTests
{
    [Fact]
    public void Build_ValidatesAndOrders()
    {
        var rows = new[]
        {
            TemplateRow.Empty("a") with { ItemName = " 吐出圧力 ", InputType = InputType.Numeric, Min = "0.8", Max = "0.6", Unit = "MPa" },
            TemplateRow.Empty("b"),
            TemplateRow.Empty("c") with { ItemName = "異音", Unit = "x", Min = "1" },
        };
        var built = TemplateRows.Build(rows);
        Assert.Equal("下限は上限以下にしてください。", built.Errors["a"]);
        Assert.Equal("項目名を入力してください。", built.Errors["b"]);
        Assert.False(built.Errors.ContainsKey("c"));
        Assert.Equal(2, built.Items[2].DisplayOrder);
        Assert.Null(built.Items[2].Unit); // 数値以外は単位・基準を送らない
        Assert.Null(built.Items[2].MinimumValue);
        Assert.Equal("吐出圧力", built.Items[0].ItemName);
    }

    [Fact]
    public void WithInputType_ClearsHiddenValues()
    {
        var row = TemplateRow.Empty("a") with { InputType = InputType.Numeric, Unit = "A", Min = "1", Max = "2" };
        var changed = row.WithInputType(InputType.Text);
        Assert.Equal(("", "", ""), (changed.Unit, changed.Min, changed.Max));
    }

    [Fact]
    public void Move()
    {
        Assert.Equal(new[] { 2, 1, 3 }, TemplateRows.Move(new[] { 1, 2, 3 }, 1, -1));
        Assert.Equal(new[] { 1, 2, 3 }, TemplateRows.Move(new[] { 1, 2, 3 }, 2, 1));
    }
}

public class ScheduleFormTests
{
    private static TemplateSummary T(EquipmentType type)
        => new(Guid.NewGuid(), "C", "N", type, 1, true, true, null, 3, DateTimeOffset.UtcNow, null);

    [Fact]
    public void InitialDate_IsNotInThePast()
    {
        var today = new DateOnly(2026, 12, 15);
        Assert.Equal(today, ScheduleForm.InitialDate(today.AddDays(-3), today));
        Assert.Equal(today.AddDays(2), ScheduleForm.InitialDate(today.AddDays(2), today));
    }

    [Fact]
    public void TemplateAfterEquipmentChange()
    {
        var air = T(EquipmentType.AirCompressor);
        var pump1 = T(EquipmentType.CoolingWaterPump);
        var pump2 = T(EquipmentType.CoolingWaterPump);
        var all = new[] { air, pump1, pump2 };
        Assert.Equal(air.Id, ScheduleForm.TemplateAfterEquipmentChange(all, null, EquipmentType.AirCompressor)); // 1つだけなら選ぶ
        Assert.Null(ScheduleForm.TemplateAfterEquipmentChange(all, air.Id, EquipmentType.CoolingWaterPump)); // 合わない＋候補が複数
        Assert.Equal(pump2.Id, ScheduleForm.TemplateAfterEquipmentChange(all, pump2.Id, EquipmentType.CoolingWaterPump)); // 合えばそのまま
        Assert.Null(ScheduleForm.TemplateAfterEquipmentChange(all, air.Id, null));
    }
}
