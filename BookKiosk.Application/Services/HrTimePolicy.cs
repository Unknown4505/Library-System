namespace BookKiosk.Application.Services;

public static class HrTimePolicy
{
    private static readonly TimeZoneInfo Vietnam = ResolveVietnamTimeZone();
    public static DateTime VietnamNow(TimeProvider timeProvider) => TimeZoneInfo.ConvertTimeFromUtc(timeProvider.GetUtcNow().UtcDateTime, Vietnam);
    public static decimal DurationHours(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var from = date.ToDateTime(start); var to = date.ToDateTime(end);
        if (end < start) to = to.AddDays(1);
        return (decimal)(to - from).TotalHours;
    }
    private static TimeZoneInfo ResolveVietnamTimeZone()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Bangkok" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        throw new InvalidOperationException("Không tìm thấy múi giờ Việt Nam trên máy chủ.");
    }
}
