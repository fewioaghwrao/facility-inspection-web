using FacilityInspection.Application.Abstractions;

namespace FacilityInspection.Infrastructure.Observability;

public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    private static readonly TimeZoneInfo BusinessZone = ResolveTokyo();

    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public DateOnly TodayInBusinessZone => DateOnly.FromDateTime(ToBusinessTime(UtcNow).DateTime);

    public DateTimeOffset ToBusinessTime(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, BusinessZone);

    public DateTimeOffset BusinessDayStartUtc(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, BusinessZone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static TimeZoneInfo ResolveTokyo()
    {
        // .NET 6+ は Windows でも IANA ID を解決できるが、ICU 無効環境向けに Windows ID へフォールバック
        foreach (var id in new[] { "Asia/Tokyo", "Tokyo Standard Time" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var tz))
            {
                return tz;
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
    }
}
