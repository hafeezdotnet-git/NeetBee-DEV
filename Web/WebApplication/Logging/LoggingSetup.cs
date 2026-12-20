using Serilog;
using Serilog.Events;

namespace iTutor.Web.Logging;

/// <summary>
/// Logging for the web application.
/// - Levels come from the "Serilog:MinimumLevel" section of appsettings.json (Verbose, Debug, Information, Warning, Error, Fatal).
/// - Output goes to the console and to a daily file: web-yyyyMMdd.log. The folder is "LogFiles:Directory" (default "logs");
///   when the hosting does not allow writing there, App_Data\logs and then the server's temp folder are tried.
/// - Warnings and errors also go to their own daily file, errors-yyyyMMdd.log, in the same folder (kept 30 days),
///   and are kept in memory for Admin > Error Log (<see cref="RecentLogSink"/>).
/// - Each line carries the CorrelationId of the request it belongs to.
/// </summary>
public static class LoggingSetup
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{CorrelationId}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>The folder the daily log file is written to, or null when no folder could be written.</summary>
    public static string? ActiveLogDirectory { get; private set; }

    /// <summary>File name prefix of the errors-only file: errors-20261220.log.</summary>
    public const string ErrorFilePrefix = "errors";

    /// <summary>The file name prefix, e.g. "web" for web-20261220.log.</summary>
    public static string FilePrefix { get; private set; } = "web";

    /// <summary>Each folder tried at start-up and why it could not be used (empty when the first one worked).</summary>
    public static IReadOnlyList<string> SkippedDirectories { get; private set; } = [];

    public static WebApplicationBuilder AddNeetBeeLogging(this WebApplicationBuilder builder, string logFilePrefix)
    {
        var fileSettings = builder.Configuration.GetSection("LogFiles");
        var root = builder.Environment.ContentRootPath;
        var retainedFiles = fileSettings.GetValue("RetainedFileCount", 14);
        FilePrefix = logFilePrefix;

        // Relative folders are resolved against the site folder. Shared hosting often refuses writes there,
        // so App_Data (usually writable on Windows hosting, and never served to visitors) and temp are tried next.
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(root, fileSettings["Directory"] ?? "logs")),
            Path.Combine(root, "App_Data", "logs"),
            Path.Combine(Path.GetTempPath(), "NeetBee", "logs")
        };
        var skipped = new List<string>();
        ActiveLogDirectory = candidates.Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(dir => CanWrite(dir, skipped));
        SkippedDirectories = skipped;

        builder.Host.UseSerilog((context, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .Enrich.FromLogContext()
                .WriteTo.Sink(RecentLogSink.Instance, LogEventLevel.Warning);

            if (ActiveLogDirectory is not null)
            {
                configuration.WriteTo.File(
                    Path.Combine(ActiveLogDirectory, $"{logFilePrefix}-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: retainedFiles,
                    shared: true,
                    outputTemplate: OutputTemplate);

                // Only warnings and errors, with full error details, so problems are quick to review.
                configuration.WriteTo.File(
                    Path.Combine(ActiveLogDirectory, $"{ErrorFilePrefix}-.log"),
                    restrictedToMinimumLevel: LogEventLevel.Warning,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: fileSettings.GetValue("ErrorFileRetainedCount", 30),
                    shared: true,
                    outputTemplate: OutputTemplate);
            }
        });

        return builder;
    }

    /// <summary>The newest full log file, or null when there is none.</summary>
    public static FileInfo? LatestLogFile() => Latest(FilePrefix);

    /// <summary>The newest errors-only file, or null when nothing has gone wrong yet.</summary>
    public static FileInfo? LatestErrorFile() => Latest(ErrorFilePrefix);

    /// <summary>Every log file (full and errors-only), newest first, for Admin > Error Log.</summary>
    public static IReadOnlyList<FileInfo> AllLogFiles()
    {
        if (ActiveLogDirectory is null || !Directory.Exists(ActiveLogDirectory)) return [];
        return new DirectoryInfo(ActiveLogDirectory).GetFiles("*.log")
            .Where(f => f.Name.StartsWith(FilePrefix + "-", StringComparison.OrdinalIgnoreCase)
                     || f.Name.StartsWith(ErrorFilePrefix + "-", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
    }

    private static FileInfo? Latest(string prefix)
    {
        if (ActiveLogDirectory is null || !Directory.Exists(ActiveLogDirectory)) return null;
        return new DirectoryInfo(ActiveLogDirectory).GetFiles($"{prefix}-*.log")
            .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
    }

    /// <summary>Creates the folder if needed and writes a small test file in it.</summary>
    private static bool CanWrite(string directory, List<string> skipped)
    {
        try
        {
            Directory.CreateDirectory(directory);
            // Overwrites one small file rather than deleting it, since some hosting allows writing but not deleting.
            File.WriteAllText(Path.Combine(directory, ".write-test"), DateTime.UtcNow.ToString("O"));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            skipped.Add($"{directory}: {ex.Message}");
            return false;
        }
    }
}
