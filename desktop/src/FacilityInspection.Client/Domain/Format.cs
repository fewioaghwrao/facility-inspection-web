using System.Globalization;

namespace FacilityInspection.Client.Domain;

/// <summary>
/// 日付・数値の表示（frontend/lib/format.ts の移植）。
/// 業務日は Asia/Tokyo（要件定義書 8章）。端末のタイムゾーンに依存しない。
/// 予定日（YYYY-MM-DD）は <see cref="DateOnly"/> で扱い、タイムゾーン変換しない（詳細設計書 11.3）。
/// </summary>
public static class Format
{
    private static readonly CultureInfo Ja = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly string[] Weekdays = ["日", "月", "火", "水", "木", "金", "土"];

    public static TimeZoneInfo BusinessTimeZone { get; } = ResolveTokyo();

    /// <summary>業務日の今日。</summary>
    public static DateOnly TodayInBusinessZone(DateTimeOffset? now = null)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now ?? DateTimeOffset.UtcNow, BusinessTimeZone).DateTime);

    public static string WeekdayJa(DateOnly date) => Weekdays[(int)date.DayOfWeek];

    /// <summary>11月23日（月）</summary>
    public static string DateJa(DateOnly date, bool withWeekday = true)
        => withWeekday ? $"{date.Month}月{date.Day}日（{WeekdayJa(date)}）" : $"{date.Month}月{date.Day}日";

    /// <summary>2026年11月23日</summary>
    public static string FullDateJa(DateOnly date) => $"{date.Year}年{date.Month}月{date.Day}日";

    /// <summary>UTC の日時を業務タイムゾーンで表示する（例：11/23 09:05）。</summary>
    public static string DateTimeJa(DateTimeOffset? utc)
    {
        if (utc is not { } value)
        {
            return "—";
        }

        var local = TimeZoneInfo.ConvertTime(value, BusinessTimeZone);
        return $"{local.Month}/{local.Day} {local:HH:mm}";
    }

    public static string Number(decimal? value, string? unit = null)
    {
        if (value is not { } v)
        {
            return "—";
        }

        var text = v.ToString("#,0.####", Ja);
        return string.IsNullOrEmpty(unit) ? text : $"{text} {unit}";
    }

    /// <summary>入力欄に戻すときの数値（桁区切りなし）。</summary>
    public static string NumberForInput(decimal? value)
        => value is { } v ? v.ToString("0.############################", CultureInfo.InvariantCulture) : string.Empty;

    public static string Bytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024.0:0} KB";
        }

        return $"{bytes / 1024.0 / 1024.0:0.0} MB";
    }

    /// <summary>判定基準の文言（例：0.6～0.8 MPa、10 以上）。基準がなければ null。</summary>
    public static string? Range(decimal? min, decimal? max, string? unit)
    {
        if (min is not null && max is not null)
        {
            return $"{Number(min)}～{Number(max, unit)}";
        }

        if (min is not null)
        {
            return $"{Number(min, unit)} 以上";
        }

        if (max is not null)
        {
            return $"{Number(max, unit)} 以下";
        }

        return null;
    }

    public static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    public static DateOnly LastOfMonth(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));

    private static TimeZoneInfo ResolveTokyo()
    {
        // .NET は Windows でも ICU があれば IANA 名を解決できる。古い環境向けに Windows 名も試す
        foreach (var id in new[] { "Asia/Tokyo", "Tokyo Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
            }
        }

        // 日本は夏時間がないので固定オフセットで代替できる
        return TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
    }
}
