namespace HomeworkTutor.Domain;

/// <summary>
/// 业务时间统一用中国时区（UTC+8）。
/// 库内 CreatedAt/UpdatedAt/SubmittedAt 等用户可见时间均存北京时间（无时区偏移），避免 UTC 与本地差 8 小时。
/// 仅进程内超时、Token 过期等仍用 <see cref="DateTime.UtcNow"/>。
/// </summary>
public static class AppClock
{
    private static readonly TimeZoneInfo China =
        ResolveChinaTimeZone();

    public static TimeZoneInfo TimeZone => China;

    /// <summary>当前北京时间（Kind = Unspecified，写入 SQL / JSON 时不带 Z）。</summary>
    public static DateTime ChinaNow =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, China), DateTimeKind.Unspecified);

    public static DateTime ToChina(DateTime utcOrUnspecified)
    {
        if (utcOrUnspecified.Kind == DateTimeKind.Utc)
            return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utcOrUnspecified, China), DateTimeKind.Unspecified);
        // 已按业务约定视为北京时间
        return DateTime.SpecifyKind(utcOrUnspecified, DateTimeKind.Unspecified);
    }

    private static TimeZoneInfo ResolveChinaTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");
        }
    }
}
