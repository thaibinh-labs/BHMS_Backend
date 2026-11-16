namespace BHMS_Backend.Domain.Common;

/// <summary>Business dates follow the Asia/Ho_Chi_Minh calendar, not the client or server locale.</summary>
public static class BusinessCalendar
{
    public const string TimeZoneId = "Asia/Ho_Chi_Minh";

    private static readonly TimeZoneInfo s_zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public static DateOnly Today(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, s_zone).DateTime);
}
