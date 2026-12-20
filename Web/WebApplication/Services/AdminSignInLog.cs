using System.Collections.Concurrent;

namespace iTutor.Web.Services;

/// <summary>One admin portal sign-in attempt, for Admin > System Maintenance > Security.</summary>
/// <param name="Kind">"ok" (signed in), "fail" (refused) or "info" (a step, such as a code being emailed).</param>
public sealed record AdminSignInAttempt(DateTimeOffset Timestamp, string UserName, string? IpAddress, string Outcome, string Kind);

/// <summary>
/// The latest admin sign-in attempts (successful and failed), kept in memory since the site last started.
/// Every attempt is also written to the log file.
/// </summary>
public static class AdminSignInLog
{
    public const int Capacity = 200;
    private static readonly ConcurrentQueue<AdminSignInAttempt> Entries = new();

    public static void Ok(HttpContext http, string? userName, string outcome) => Add(http, userName, outcome, "ok");
    public static void Fail(HttpContext http, string? userName, string outcome) => Add(http, userName, outcome, "fail");
    public static void Info(HttpContext http, string? userName, string outcome) => Add(http, userName, outcome, "info");

    private static void Add(HttpContext http, string? userName, string outcome, string kind)
    {
        Entries.Enqueue(new AdminSignInAttempt(DateTimeOffset.UtcNow,
            string.IsNullOrWhiteSpace(userName) ? "(blank)" : userName.Trim(),
            http.Connection.RemoteIpAddress?.ToString(), outcome, kind));
        while (Entries.Count > Capacity && Entries.TryDequeue(out _)) { }
    }

    /// <summary>Newest first.</summary>
    public static IReadOnlyList<AdminSignInAttempt> Snapshot() => Entries.Reverse().ToList();
}
