using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Logging;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin > Error Log: the most recent warnings and errors (kept in memory since the site last started),
/// where the daily log file is written, and a download of the newest log file.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/ErrorLog")]
public sealed class AdminErrorLogController(ILogger<AdminErrorLogController> logger) : Controller
{
    [HttpGet("")]
    public IActionResult Index(string? level = null)
    {
        ViewData["Title"] = "Error Log";
        ViewData["Active"] = "error-log";

        // "Error" = errors only, "Warning" = warnings only, anything else = both.
        var filter = string.Equals(level, "Error", StringComparison.OrdinalIgnoreCase) ? "Error"
            : string.Equals(level, "Warning", StringComparison.OrdinalIgnoreCase) ? "Warning"
            : "All";
        var entries = RecentLogSink.Instance.Snapshot();
        if (filter == "Error") entries = entries.Where(e => e.Level is "Error" or "Fatal").ToList();
        else if (filter == "Warning") entries = entries.Where(e => e.Level == "Warning").ToList();

        return View("~/Views/AdminErrorLog/Index.cshtml", new AdminErrorLogViewModel
        {
            Entries = entries,
            Filter = filter,
            LogDirectory = LoggingSetup.ActiveLogDirectory,
            SkippedDirectories = LoggingSetup.SkippedDirectories,
            Files = LoggingSetup.AllLogFiles()
        });
    }

    /// <summary>
    /// Downloads one log file (read while the app keeps writing to it). Only files in the log folder list can be
    /// downloaded; the name is matched against that list, never used as a path.
    /// </summary>
    [HttpGet("Download")]
    public IActionResult Download(string? name = null)
    {
        var files = LoggingSetup.AllLogFiles();
        var file = string.IsNullOrEmpty(name)
            ? LoggingSetup.LatestErrorFile() ?? LoggingSetup.LatestLogFile()
            : files.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (file is null) return NotFound("That log file does not exist.");

        logger.LogInformation("Log file {File} downloaded by {Admin}", file.Name, User.Identity?.Name);
        var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return File(stream, "text/plain", file.Name);
    }
}

/// <summary>Admin > Error Log page.</summary>
public sealed class AdminErrorLogViewModel
{
    public IReadOnlyList<RecentLogEntry> Entries { get; init; } = [];
    /// <summary>"All", "Error" or "Warning".</summary>
    public string Filter { get; init; } = "All";
    public string? LogDirectory { get; init; }
    public IReadOnlyList<string> SkippedDirectories { get; init; } = [];
    public IReadOnlyList<FileInfo> Files { get; init; } = [];
}
