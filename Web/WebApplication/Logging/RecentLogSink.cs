using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace iTutor.Web.Logging;

/// <summary>One warning or error kept in memory for Admin > Error Log.</summary>
public sealed record RecentLogEntry(
    DateTimeOffset Timestamp, string Level, string? Source, string Message, string? Exception, string? CorrelationId);

/// <summary>
/// Keeps the most recent warnings and errors in memory, so Admin > Error Log can show them even when the
/// hosting does not let the app write log files. Cleared when the site restarts.
/// </summary>
public sealed class RecentLogSink : ILogEventSink
{
    public const int Capacity = 500;

    public static RecentLogSink Instance { get; } = new();

    private readonly ConcurrentQueue<RecentLogEntry> _entries = new();

    public void Emit(LogEvent logEvent)
    {
        _entries.Enqueue(new RecentLogEntry(
            logEvent.Timestamp,
            logEvent.Level.ToString(),
            Text(logEvent, "SourceContext"),
            logEvent.RenderMessage(),
            logEvent.Exception?.ToString(),
            Text(logEvent, "CorrelationId")));

        while (_entries.Count > Capacity && _entries.TryDequeue(out _)) { }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<RecentLogEntry> Snapshot() => _entries.Reverse().ToList();

    private static string? Text(LogEvent logEvent, string name) =>
        logEvent.Properties.TryGetValue(name, out var value) && value is ScalarValue { Value: { } v } ? v.ToString() : null;
}
