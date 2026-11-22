namespace FacilityInspection.Application.Abstractions;

/// <summary>時刻は必ずここから取る。保存は UTC、業務日の判定は Asia/Tokyo（要件定義書 8章）。</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    /// <summary>業務タイムゾーン（Asia/Tokyo）での今日。</summary>
    DateOnly TodayInBusinessZone { get; }

    DateTimeOffset ToBusinessTime(DateTimeOffset utc);

    /// <summary>業務日（Asia/Tokyo）の 0:00 を UTC で返す。日付指定の期間検索に使う。</summary>
    DateTimeOffset BusinessDayStartUtc(DateOnly date);
}
