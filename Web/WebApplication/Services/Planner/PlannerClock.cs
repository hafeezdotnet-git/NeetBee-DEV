namespace iTutor.Web.Services;

/// <summary>
/// The member's calendar date for the planner. NEET BEE members study by Indian time, so "today" and the
/// completion date of a task use Planner:TimeZone (default Asia/Kolkata), not the server's time zone.
/// </summary>
public sealed class PlannerClock
{
    private readonly TimeZoneInfo zone;

    public PlannerClock(IConfiguration configuration, ILogger<PlannerClock> logger)
    {
        var configured = configuration["Planner:TimeZone"];
        zone = Find(configured) ?? Find("Asia/Kolkata") ?? Find("India Standard Time")
            ?? TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromMinutes(330), "India Standard Time", "India Standard Time");

        if (!string.IsNullOrWhiteSpace(configured) && Find(configured) is null)
            logger.LogWarning("Planner:TimeZone {TimeZone} was not found; using {Zone}", configured, zone.Id);
    }

    /// <summary>The member's local date now.</summary>
    public DateOnly Today => ToLocalDate(DateTime.UtcNow);

    /// <summary>The member's local date for a UTC time.</summary>
    public DateOnly ToLocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));

    /// <summary>The member's local date and time for a UTC time (used to show when a test was taken).</summary>
    public DateTime ToLocalTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    /// <summary>Monday of the week that contains the date.</summary>
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static TimeZoneInfo? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
    }
}
