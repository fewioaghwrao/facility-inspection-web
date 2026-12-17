using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;

namespace FacilityInspection.Client.Tests;

/// <summary>境界値：業務日の切り替わり、月末・うるう年、数値の桁・符号、URL、エラーの解釈。</summary>
public class DateBoundaryTests
{
    [Theory]
    [InlineData("2026-12-14T14:59:59Z", "2026-12-14")] // 日本時間 23:59:59
    [InlineData("2026-12-14T15:00:00Z", "2026-12-15")] // 日本時間 0:00:00 で翌日
    [InlineData("2026-12-31T15:00:00Z", "2027-01-01")] // 年またぎ
    [InlineData("2028-02-28T15:00:00Z", "2028-02-29")] // うるう日
    public void TodayInBusinessZone_SwitchesAtTokyoMidnight(string utc, string expected)
        => Assert.Equal(DateOnly.Parse(expected), Format.TodayInBusinessZone(DateTimeOffset.Parse(utc)));

    [Fact]
    public void TodayInBusinessZone_IgnoresTheOffsetOfTheInput()
        => Assert.Equal(new DateOnly(2026, 12, 15), Format.TodayInBusinessZone(new DateTimeOffset(2026, 12, 14, 7, 0, 0, TimeSpan.FromHours(-8)))); // 15:00Z

    [Theory]
    [InlineData(2028, 2, 29)]
    [InlineData(2027, 2, 28)]
    [InlineData(2026, 12, 31)]
    [InlineData(2026, 4, 30)]
    public void LastOfMonth(int y, int m, int lastDay)
        => Assert.Equal(new DateOnly(y, m, lastDay), Format.LastOfMonth(new DateOnly(y, m, 10)));

    [Fact]
    public void DateTimeJa_ShowsTokyoTimeAcrossYearBoundary()
        => Assert.Equal("1/1 00:30", Format.DateTimeJa(new DateTimeOffset(2026, 12, 31, 15, 30, 0, TimeSpan.Zero)));

    [Fact]
    public void DateTimeJa_NullIsDash() => Assert.Equal("—", Format.DateTimeJa(null));

    [Theory]
    [InlineData(2026, 11, 29, "11月29日（日）")]
    [InlineData(2026, 12, 5, "12月5日（土）")]
    public void DateJa_Weekdays(int y, int m, int d, string expected) => Assert.Equal(expected, Format.DateJa(new DateOnly(y, m, d)));

    [Fact]
    public void FullDateJa() => Assert.Equal("2019年4月1日", Format.FullDateJa(new DateOnly(2019, 4, 1)));
}

public class NumberBoundaryTests
{
    [Theory]
    [InlineData("-0.5", true, -0.5)]
    [InlineData("0", true, 0)]
    [InlineData("００１", true, 1)]
    [InlineData("+1", false, 0)]   // 符号は「-」だけ
    [InlineData(".5", false, 0)]   // 整数部は必須
    [InlineData("1 2", false, 0)]
    [InlineData("--1", false, 0)]
    [InlineData("1,000,000", true, 1000000)]
    [InlineData("１，２３４．５", false, 0)] // 全角カンマは受け付けない（半角カンマのみ）
    public void ParseNumericInput_Edges(string text, bool valid, double expected)
    {
        var r = Judge.ParseNumericInput(text);
        Assert.Equal(valid, r.IsValid);
        if (valid)
        {
            Assert.Equal((decimal)expected, r.Value);
        }
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)] // 下限 0 は境界で正常
    [InlineData(10, false)]
    [InlineData(10.0001, true)]
    public void PreviewAbnormal_ZeroLowerBound(double value, bool abnormal)
        => Assert.Equal(abnormal, Judge.PreviewAbnormal(InputType.Numeric, null, (decimal)value, 0m, 10m));

    [Fact]
    public void PreviewAbnormal_OneSidedRanges()
    {
        Assert.True(Judge.PreviewAbnormal(InputType.Numeric, null, 9.9m, 10m, null));
        Assert.False(Judge.PreviewAbnormal(InputType.Numeric, null, 1000m, 10m, null));
        Assert.True(Judge.PreviewAbnormal(InputType.Numeric, null, 80.1m, null, 80m));
        Assert.False(Judge.PreviewAbnormal(InputType.Numeric, null, null, 0m, 1m)); // 未入力は異常にしない
        Assert.False(Judge.PreviewAbnormal(InputType.Numeric, null, 5m, null, null)); // 基準なしは記録のみ
    }

    [Theory]
    [InlineData(0.00001, "0")] // 小数4桁まで
    [InlineData(0.00005, "0.0001")]
    [InlineData(-1234.5, "-1,234.5")]
    [InlineData(1000000, "1,000,000")]
    public void Number_Rounding(double value, string expected) => Assert.Equal(expected, Format.Number((decimal)value));

    [Fact]
    public void NumberForInput_KeepsPrecisionWithoutGrouping()
    {
        Assert.Equal("0.0001", Format.NumberForInput(0.0001m));
        Assert.Equal("-1234567.89", Format.NumberForInput(-1234567.890m));
        Assert.Equal(string.Empty, Format.NumberForInput(null));
    }

    [Theory]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1048575, "1024 KB")]
    [InlineData(1048576, "1.0 MB")]
    [InlineData(10485760, "10.0 MB")]
    public void Bytes(long bytes, string expected) => Assert.Equal(expected, Format.Bytes(bytes));

    [Fact]
    public void Gauge_HandlesEqualBoundsAndOneSidedRanges()
    {
        var same = Judge.Gauge(5, 5, 5); // 幅 0 でも割り算で壊れない
        Assert.InRange(same.Position, 0, 1);
        var onlyMax = Judge.Gauge(0, null, 10);
        Assert.InRange(onlyMax.Low, 0, onlyMax.High);
        var onlyMin = Judge.Gauge(-100, 0, null);
        Assert.Equal(0, onlyMin.Position); // 範囲外は端に張り付く
    }

    [Fact]
    public void TemplateRows_EqualMinMaxIsAllowed_AndNegativeRanges()
    {
        var built = TemplateRows.Build([
            TemplateRow.Empty("a") with { ItemName = "温度", InputType = InputType.Numeric, Min = "-10", Max = "-10" },
            TemplateRow.Empty("b") with { ItemName = "差圧", InputType = InputType.Numeric, Min = "abc" },
        ]);
        Assert.False(built.Errors.ContainsKey("a"));
        Assert.Equal(-10m, built.Items[0].MinimumValue);
        Assert.Equal("下限・上限は数値で入力してください。", built.Errors["b"]);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(5, 0)]
    public void TemplateRows_MoveOutOfRange_ReturnsSameRows(int index, int delta)
    {
        var rows = new[] { "a", "b" };
        Assert.Same(rows, TemplateRows.Move(rows, index, delta));
    }

    [Fact]
    public void RangeLabel_WithoutCriteria()
    {
        Assert.Equal("（基準なし）", TemplateRows.RangeLabel(null, null, null));
        Assert.Equal("（mm）", TemplateRows.RangeLabel(null, null, "mm"));
        Assert.Equal("0～0 A", TemplateRows.RangeLabel(0m, 0m, "A"));
    }
}

public class ApiBoundaryTests
{
    [Theory]
    [InlineData("  https://facility-api.oybusin.com  ", "https://facility-api.oybusin.com/")]
    [InlineData("https://host/sub/path#frag", "https://host/sub/path/")]
    [InlineData("http://192.168.0.10:8080", "http://192.168.0.10:8080/")]
    public void TryParseServerUrl_Normalizes(string input, string expected)
    {
        Assert.True(ApiClient.TryParseServerUrl(input, out var uri));
        Assert.Equal(expected, uri.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://")]
    public void TryParseServerUrl_Rejects(string? input) => Assert.False(ApiClient.TryParseServerUrl(input, out _));

    [Fact]
    public void BuildPath_KeepsRelativeSoSubPathIsPreserved()
        => Assert.Equal("api/v1/x?a=1", ApiClient.BuildPath("/x", new Query().Add("a", 1)));

    [Fact]
    public void Query_EncodesSpecialCharacters_AndSkipsEmpty()
    {
        var q = new Query().Add("q", "A&B = 設備/1").Add("empty", string.Empty).Add("none", (string?)null).Add("flag", false).Add("n", (int?)null);
        Assert.Equal("q=A%26B%20%3D%20%E8%A8%AD%E5%82%99%2F1&flag=false", q.ToString());
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("name")]
    [InlineData("$.name")]
    [InlineData("NAME")]
    public void FieldError_MatchesKeyCaseInsensitively(string key)
    {
        var e = ApiError.FromResponse(422, "{\"errors\":{\"" + key + "\":[\"必須です。\",\"100文字以内です。\"]}}");
        Assert.Equal("必須です。 100文字以内です。", e.FieldError("name"));
        Assert.Null(e.FieldError("code"));
    }

    [Theory]
    [InlineData(401, null, "unauthenticated", "ログインが必要です。")]
    [InlineData(403, null, "forbidden", "この操作を行う権限がありません。")]
    [InlineData(404, "", "not_found", "対象が見つかりません。")]
    [InlineData(502, "<html>Bad Gateway</html>", "internal_error", "サーバーでエラーが発生しました。時間をおいて再試行してください。")]
    [InlineData(409, """{"code":"stale_revision"}""", "stale_revision", "他の端末で更新されています。最新の内容を読み込んでから操作してください。")]
    [InlineData(418, null, "unknown", "エラーが発生しました（418）。")]
    public void FromResponse_FallbackMessages(int status, string? body, string code, string message)
    {
        var e = ApiError.FromResponse(status, body);
        Assert.Equal(code, e.Code);
        Assert.Equal(message, ErrorMessages.For(e));
    }

    [Fact]
    public void FromResponse_PrefersDetailOverTitle_AndKeepsTraceId()
    {
        var withDetail = ApiError.FromResponse(409, """{"title":"Conflict","detail":"同じ設備・同じ日の予定があります。","code":"schedule_duplicate","traceId":"t-1"}""");
        Assert.Equal("同じ設備・同じ日の予定があります。", ErrorMessages.For(withDetail));
        Assert.Equal("t-1", withDetail.TraceId);
        var titleOnly = ApiError.FromResponse(400, """{"title":"Bad Request"}""");
        Assert.Equal("Bad Request", ErrorMessages.For(titleOnly));
        Assert.True(ApiError.FromResponse(409, """{"code":"stale_revision"}""").IsStale);
    }

    [Fact]
    public void ErrorMessages_NetworkAndUnexpected()
    {
        Assert.Equal("サーバーに接続できません。接続先とネットワークを確認してください。", ErrorMessages.For(new ApiError(0, ErrorCodes.NetworkError)));
        Assert.StartsWith("予期しないエラーが発生しました", ErrorMessages.For(new InvalidOperationException("x")));
    }
}

public class LabelTests
{
    [Fact]
    public void EveryEnumValueHasAJapaneseLabel()
    {
        Assert.All(Enum.GetValues<AuditActionType>(), a => Assert.NotEqual(a.ToString(), Labels.AuditAction(a)));
        Assert.All(Enum.GetValues<AuditEntityType>(), e => Assert.NotEqual(e.ToString(), Labels.AuditEntity(e)));
        Assert.All(Enum.GetValues<EquipmentType>(), t => Assert.False(string.IsNullOrEmpty(Labels.EquipmentType(t))));
        Assert.All(Enum.GetValues<EquipmentStatus>(), s => Assert.NotEqual(s.ToString(), Labels.EquipmentStatus(s)));
        Assert.All(Enum.GetValues<InputType>(), t => Assert.NotEqual(t.ToString(), Labels.InputType(t)));
        Assert.All(Enum.GetValues<InspectionStatus>(), s => Assert.False(string.IsNullOrEmpty(Labels.Status(s).Mark)));
    }

    [Fact]
    public void CanStart_OnlyBeforeCompletion()
    {
        Assert.True(Labels.CanStart(InspectionStatus.NotStarted));
        Assert.True(Labels.CanStart(InspectionStatus.Returned));
        Assert.True(Labels.CanStart(InspectionStatus.InProgress));
        Assert.False(Labels.CanStart(InspectionStatus.Completed));
        Assert.False(Labels.CanStart(InspectionStatus.Approved));
    }

    [Fact]
    public void ResultValue_ForEachInputType()
    {
        InspectionResult R(InputType t, bool? check = null, decimal? num = null, string? text = null)
            => new(Guid.NewGuid(), Guid.NewGuid(), 0, "項目", t, "MPa", null, null, true, check, num, text, false, null, []);
        Assert.Equal("異常", Labels.ResultValue(R(InputType.NormalAbnormal, false)));
        Assert.Equal("実施", Labels.ResultValue(R(InputType.DoneNotDone, true)));
        Assert.Equal("未入力", Labels.ResultValue(R(InputType.DoneNotDone)));
        Assert.Equal("0.72 MPa", Labels.ResultValue(R(InputType.Numeric, num: 0.72m)));
        Assert.Equal("未入力", Labels.ResultValue(R(InputType.Text)));
    }

    [Fact]
    public void AbnormalValue_WithRange()
    {
        AbnormalResult A(decimal? min, decimal? max) => new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 1), Guid.NewGuid(), "AC-01", "コンプ", "機械室", "第1",
            "圧力", InputType.Numeric, null, 0.9m, "MPa", min, max, null, InspectionStatus.Completed, null, null, 0);
        Assert.Equal("0.9 MPa（基準 0.6～0.8）", Labels.AbnormalValue(A(0.6m, 0.8m), withRange: true));
        Assert.Equal("0.9 MPa（基準 0.8 以下）", Labels.AbnormalValue(A(null, 0.8m), withRange: true));
        Assert.Equal("0.9 MPa", Labels.AbnormalValue(A(0.6m, 0.8m), withRange: false));
    }
}
