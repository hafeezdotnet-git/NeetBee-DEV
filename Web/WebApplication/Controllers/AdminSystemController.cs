using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using iTutor.Common.Architecture;
using iTutor.Common.Caching;
using iTutor.Web.Logging;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin > System Maintenance: System Health (checks and a test email), Maintenance Mode, Clear Cache and Security.
/// Error Log is in <see cref="AdminErrorLogController"/>.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/System")]
public sealed class AdminSystemController(
    IConfiguration configuration,
    IWebHostEnvironment environment,
    IOptions<AdminOptions> adminOptions,
    INeetBeeCache cache,
    IMemoryCache memory,
    ILogger<AdminSystemController> logger) : Controller
{
    private static readonly DateTimeOffset StartedUtc = DateTimeOffset.UtcNow;
    private string Actor => User.Identity?.Name ?? "admin";

    // Tables the site needs, and the script that creates each one.
    private static readonly (string Table, string Script)[] RequiredTables =
    [
        ("dbo.Users", "001"), ("dbo.UserPlans", "007"), ("dbo.SidebarLinks", "013"), ("dbo.EmailTemplates", "016"),
        ("dbo.AdminSubUsers", "the Sub Users script"), ("dbo.EmailSettings", "028"), ("dbo.PaymentPlans", "035"),
        ("dbo.Offers", "043"), ("dbo.SidebarLinkPlans", "046"), ("dbo.WelcomePage", "046")
    ];

    // ---------------- System Health ----------------

    [HttpGet("Health")]
    public async Task<IActionResult> Health(CancellationToken ct)
    {
        ViewData["Title"] = "System Health";
        ViewData["Active"] = "system-health";

        var checks = new List<HealthCheck>();
        var db = await CheckDatabaseAsync(ct);
        checks.AddRange(db.Checks);
        checks.AddRange(await CheckEmailAsync(db.Connected, ct));
        checks.AddRange(CheckSignIn());
        checks.AddRange(CheckServer());

        return View("~/Views/AdminSystem/Health.cshtml", new SystemHealthViewModel
        {
            Checks = checks,
            TestEmailTo = TempData["TestEmailTo"] as string ?? adminOptions.Value.Email ?? "",
            TestEmailResult = TempData["TestEmailResult"] as string,
            TestEmailOk = TempData["TestEmailOk"] as bool?,
            CheckedAt = DateTimeOffset.UtcNow
        });
    }

    private async Task<(bool Connected, List<HealthCheck> Checks)> CheckDatabaseAsync(CancellationToken ct)
    {
        const string group = "Database";
        var list = new List<HealthCheck>();
        var cs = configuration.GetConnectionString("NeetBee");
        if (string.IsNullOrWhiteSpace(cs))
        {
            list.Add(HealthCheck.Fail(group, "Connection string", "Not set",
                "Set ConnectionStrings__NeetBee in the server's Web.config."));
            return (false, list);
        }
        if (cs.Contains("SQL_SERVER", StringComparison.OrdinalIgnoreCase) || cs.Contains("DB_PASSWORD", StringComparison.OrdinalIgnoreCase))
        {
            list.Add(HealthCheck.Fail(group, "Connection string", "Placeholder values",
                "The project's placeholder (Server=SQL_SERVER;Database=DB_NAME...) is in use. A publish probably replaced the server's Web.config: put the real database details back."));
            return (false, list);
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(cs) { ConnectTimeout = 8 };
            var watch = Stopwatch.StartNew();
            await using var connection = new SqlConnection(builder.ConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new SqlCommand("SELECT DB_NAME(), CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(40));", connection);
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                await reader.ReadAsync(ct);
                watch.Stop();
                list.Add(HealthCheck.Ok(group, "Connection",
                    $"Connected to {reader.GetString(0)} on {builder.DataSource} in {watch.ElapsedMilliseconds} ms (SQL Server {reader.GetString(1)})"));
            }

            var missing = new List<string>();
            foreach (var (table, script) in RequiredTables)
            {
                await using var exists = new SqlCommand("SELECT CASE WHEN OBJECT_ID(@t, 'U') IS NULL THEN 0 ELSE 1 END;", connection);
                exists.Parameters.AddWithValue("@t", table);
                if ((int)(await exists.ExecuteScalarAsync(ct) ?? 0) == 0) missing.Add($"{table} (script {script})");
            }
            list.Add(missing.Count == 0
                ? HealthCheck.Ok(group, "Tables", $"All {RequiredTables.Length} checked tables exist")
                : HealthCheck.Warn(group, "Tables", $"{missing.Count} missing: {string.Join(", ", missing)}",
                    "Run the listed scripts from the Database folder on the live database."));
            return (true, list);
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            logger.LogError(ex, "System Health: the database could not be reached");
            list.Add(HealthCheck.Fail(group, "Connection", ex.Message,
                "Check ConnectionStrings__NeetBee in Web.config, and that the database is running in the GrabWeb panel."));
            return (false, list);
        }
    }

    private async Task<List<HealthCheck>> CheckEmailAsync(bool dbConnected, CancellationToken ct)
    {
        const string group = "Email";
        var list = new List<HealthCheck>();
        string? host = null, from = null, source;
        int port = 0;
        bool enabled = true, hasPassword;

        // The notification service uses Admin > Email Provider (database) first, then the "Email" section of the configuration.
        (string Host, int Port, string From, bool Enabled, bool HasPassword)? stored = null;
        if (dbConnected)
        {
            try
            {
                await using var connection = new SqlConnection(configuration.GetConnectionString("NeetBee"));
                await connection.OpenAsync(ct);
                await using var command = new SqlCommand("""
                    IF OBJECT_ID('dbo.EmailSettings', 'U') IS NOT NULL
                        SELECT Host, Port, FromAddress, IsEnabled, CASE WHEN LEN([Password]) > 0 THEN 1 ELSE 0 END FROM dbo.EmailSettings WHERE Id = 1;
                    """, connection);
                await using var reader = await command.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct))
                    stored = (reader.GetString(0), reader.GetInt32(1), reader.GetString(2), reader.GetBoolean(3), reader.GetInt32(4) == 1);
            }
            catch (SqlException ex) { logger.LogWarning(ex, "System Health: email settings could not be read"); }
        }

        var configPassword = !string.IsNullOrWhiteSpace(configuration["Email:Password"]);
        if (stored is { } s)
        {
            (host, port, from, enabled) = (s.Host, s.Port, s.From, s.Enabled);
            hasPassword = s.HasPassword || configPassword;
            source = "Admin > Email Provider";
        }
        else
        {
            host = configuration["Email:Host"];
            port = configuration.GetValue("Email:Port", 0);
            from = configuration["Email:FromAddress"];
            hasPassword = configPassword;
            source = "Web.config / appsettings (Email section)" + (dbConnected ? "" : ", because the database cannot be read");
        }

        list.Add(string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)
            ? HealthCheck.Fail(group, "Mail server", "Not set", "Set the server and from address on Admin > Email Provider.")
            : HealthCheck.Ok(group, "Mail server", $"{host}:{port}, from {from} (settings from {source})"));
        list.Add(enabled
            ? HealthCheck.Ok(group, "Sending", "Switched on")
            : HealthCheck.Fail(group, "Sending", "Switched off on Admin > Email Provider", "No email is sent, including admin sign-in codes."));
        list.Add(hasPassword
            ? HealthCheck.Ok(group, "Password", "Set (never shown)")
            : HealthCheck.Fail(group, "Password", "Not set",
                "Set it on Admin > Email Provider or as Email__Password in Web.config. For Gmail use an app password."));
        list.Add(HealthCheck.Info(group, "Test", "Use \"Send test email\" below to check that mail really goes out."));
        return list;
    }

    private List<HealthCheck> CheckSignIn()
    {
        const string group = "Sign-in and security";
        var admin = adminOptions.Value;
        var list = new List<HealthCheck>();
        var architecture = ArchitectureSettings.From(configuration);
        list.Add(architecture.Mode == ArchitectureMode.ThreeTier
            ? HealthCheck.Ok(group, "Sign-in mode", "Three-tier (sign-in runs inside the web app)")
            : HealthCheck.Fail(group, "Sign-in mode", $"Architecture:EnableThreeTier is '{architecture.ConfiguredValue}'",
                "On GrabWeb set Architecture__EnableThreeTier to Y in Web.config, otherwise member sign-in fails."));

        var jwt = configuration["Authentication:Jwt:SigningKey"];
        list.Add(string.IsNullOrWhiteSpace(jwt) || jwt.Length < 32
            ? HealthCheck.Fail(group, "Token signing key", "Missing or too short", "Set Authentication__Jwt__SigningKey (at least 32 characters) in Web.config.")
            : HealthCheck.Ok(group, "Token signing key", "Set"));

        var google = !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientId"])
                     && !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientSecret"]);
        list.Add(google
            ? HealthCheck.Ok(group, "Google sign-in", "Client ID and secret set")
            : HealthCheck.Warn(group, "Google sign-in", "Not set up", "Set Authentication__Google__ClientId and ClientSecret in Web.config."));

        list.Add(admin.RequireEmailCode
            ? HealthCheck.Ok(group, "Admin email code", $"Required (main admin code goes to {AdminLoginOtpService.Mask(admin.Email ?? "")})")
            : HealthCheck.Fail(group, "Admin email code", "OFF (Admin__RequireEmailCode = false)",
                "The admin portal is protected only by passwords. Remove Admin__RequireEmailCode from Web.config once email works."));

        list.Add(configuration.GetValue("Session:SecureCookies", false) || !environment.IsProduction()
            ? HealthCheck.Ok(group, "Secure cookies", configuration.GetValue("Session:SecureCookies", false) ? "On" : "Off (not production)")
            : HealthCheck.Warn(group, "Secure cookies", "Off", "Set Session__SecureCookies to true in Web.config for the live site."));
        return list;
    }

    private List<HealthCheck> CheckServer()
    {
        const string group = "Server";
        var list = new List<HealthCheck>
        {
            MaintenanceController.IsEnabled(configuration)
                ? HealthCheck.Warn(group, "Maintenance mode", "ON: visitors see the maintenance page", "Switch it off on Maintenance Mode.")
                : HealthCheck.Ok(group, "Maintenance mode", "Off"),
            LoggingSetup.ActiveLogDirectory is { } logs
                ? HealthCheck.Ok(group, "Log files", logs)
                : HealthCheck.Warn(group, "Log files", "No folder can be written", "Give the site write permission on App_Data."),
            cache.IsRedisAvailable
                ? HealthCheck.Ok(group, "Cache", "Redis connected")
                : HealthCheck.Info(group, "Cache", "Memory only (Redis not connected). Fine for one server."),
            HealthCheck.Info(group, "Environment", $"{environment.EnvironmentName}, .NET {Environment.Version}, server {Environment.MachineName}"),
            HealthCheck.Info(group, "Running since", StartedUtc.ToOffset(TimeSpan.FromHours(5.5)).ToString("dd MMM yyyy, HH:mm") + " (India time)")
        };
        return list;
    }

    /// <summary>Sends a short test email and shows the mail server's answer when it fails.</summary>
    [HttpPost("TestEmail")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TestEmail(string? to, [FromServices] IEmailDeliveryClient email, CancellationToken ct)
    {
        to = (to ?? "").Trim();
        TempData["TestEmailTo"] = to;
        if (to.Length is < 5 or > 254 || !to.Contains('@'))
        {
            TempData["TestEmailOk"] = false;
            TempData["TestEmailResult"] = "Enter a valid email address.";
            return RedirectToAction(nameof(Health), null, "test-email");
        }

        var started = DateTimeOffset.UtcNow;
        var html = $"<p>This is a test email from the NEET BEE admin portal, sent by {System.Net.WebUtility.HtmlEncode(Actor)} at " +
                   $"{started.ToOffset(TimeSpan.FromHours(5.5)):dd MMM yyyy, HH:mm} (India time).</p><p>If you can read this, email is working.</p>" +
                   $"<p><a href=\"{UserCreatedEmailService.WebsiteUrl}\">{UserCreatedEmailService.WebsiteUrl}</a></p>";
        EmailSendResult result;
        try
        {
            result = await email.SendAsync([to], "NEET BEE test email", html, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Test email to {To} failed", to);
            result = new EmailSendResult(0, 1, ex.Message);
        }

        if (result.Sent > 0)
        {
            logger.LogInformation("Test email sent to {To} by {Actor}", to, Actor);
            TempData["TestEmailOk"] = true;
            TempData["TestEmailResult"] = $"Sent to {to}. Check the inbox (and the spam folder).";
        }
        else
        {
            // The mail server's own answer is in the log line the sender wrote just now.
            var reason = RecentLogSink.Instance.Snapshot()
                .Where(e => e.Timestamp >= started.AddSeconds(-1) && e.Level is "Error" or "Warning")
                .Select(e => e.Exception is { } x ? $"{e.Message} — {FirstLine(x)}" : e.Message)
                .FirstOrDefault();
            TempData["TestEmailOk"] = false;
            TempData["TestEmailResult"] = "Not sent. " + (reason ?? result.Error ?? "See Error Log for the reason.");
        }
        return RedirectToAction(nameof(Health), null, "test-email");
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim();

    // ---------------- Maintenance mode ----------------

    [HttpGet("Maintenance")]
    public IActionResult Maintenance()
    {
        ViewData["Title"] = "Maintenance Mode";
        ViewData["Active"] = "system-maintenance";
        return View("~/Views/AdminSystem/Maintenance.cshtml", new MaintenanceViewModel
        {
            Switch = MaintenanceSwitch.Current,
            OnInConfiguration = MaintenanceController.IsEnabledInConfiguration(configuration)
        });
    }

    [HttpPost("Maintenance")]
    [ValidateAntiForgeryToken]
    public IActionResult SetMaintenance(bool on, string? note)
    {
        try
        {
            MaintenanceSwitch.Set(on, Actor, note);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Maintenance mode could not be saved");
            TempData["Error"] = "Maintenance mode could not be saved: the site cannot write to its App_Data folder.";
            return RedirectToAction(nameof(Maintenance));
        }

        logger.LogWarning("Maintenance mode switched {State} by {Actor}", on ? "ON" : "OFF", Actor);
        TempData["Notice"] = on
            ? "Maintenance mode is ON. Visitors now see the maintenance page; the admin portal still works."
            : "Maintenance mode is OFF. The site is open to everyone again.";
        return RedirectToAction(nameof(Maintenance));
    }

    // ---------------- Cache ----------------

    private static readonly (string Name, string Key)[] CachedSettings =
    [
        ("Member menu links", WebCacheKeys.SidebarLinks),
        ("Plan links", WebCacheKeys.PlanLinks),
        ("Welcome page", WebCacheKeys.WelcomePage),
        ("Payment plans", WebCacheKeys.PaymentPlans),
        ("Checkout terms", WebCacheKeys.CheckoutTerms),
        ("Offers & ads", WebCacheKeys.Offers),
        ("Email provider settings", WebCacheKeys.EmailProvider),
        ("SMS / WhatsApp provider settings", WebCacheKeys.MessagingProvider),
        ("Email templates", WebCacheKeys.EmailTemplates),
        ("Syllabus chapters", WebCacheKeys.SyllabusChapters)
    ];

    [HttpGet("Cache")]
    public IActionResult Cache()
    {
        ViewData["Title"] = "Clear Cache";
        ViewData["Active"] = "system-cache";
        return View("~/Views/AdminSystem/Cache.cshtml", new CacheViewModel
        {
            Items = CachedSettings.Select(c => c.Name).Append("Question bank").Append("Member plan look-ups").ToList(),
            RedisConnected = cache.IsRedisAvailable
        });
    }

    [HttpPost("Cache")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearCache([FromServices] EmailTemplateStore templates, CancellationToken ct)
    {
        foreach (var (_, key) in CachedSettings)
            await cache.RemoveAsync(key, ct);

        // Each email template is cached on its own as well.
        try
        {
            foreach (var t in await templates.ListAsync(ct))
                await cache.RemoveAsync(WebCacheKeys.EmailTemplate(t.Id), ct);
            await cache.RemoveAsync(WebCacheKeys.EmailTemplates, ct);
        }
        catch (SqlException ex) { logger.LogWarning(ex, "Clear cache: email template list could not be read"); }

        memory.Remove("questions:catalog");
        // Member plan look-ups (2 minutes each) and other small in-memory entries. Sign-in codes and security
        // checks in progress are kept elsewhere or simply asked again, so nothing important is lost.
        if (memory is MemoryCache concrete) concrete.Compact(1.0);

        logger.LogWarning("Cache cleared by {Actor}", Actor);
        TempData["Notice"] = "Cache cleared. Each item is read from the database again the next time it is used.";
        return RedirectToAction(nameof(Cache));
    }

    // ---------------- Security ----------------

    [HttpGet("Security")]
    public IActionResult Security()
    {
        ViewData["Title"] = "Security";
        ViewData["Active"] = "system-security";
        var admin = adminOptions.Value;
        return View("~/Views/AdminSystem/Security.cshtml", new SecurityViewModel
        {
            RequireEmailCode = admin.RequireEmailCode,
            MainAdminEmail = AdminLoginOtpService.Mask(admin.Email ?? ""),
            AllowedIpRanges = configuration.GetSection("AdminAccess:AllowedIpRanges").Get<string[]>() ?? [],
            YourIp = HttpContext.Connection.RemoteIpAddress?.ToString(),
            Attempts = AdminSignInLog.Snapshot()
        });
    }
}

/// <summary>One line on System Health. Status: ok, warn, fail or info.</summary>
public sealed record HealthCheck(string Group, string Name, string Status, string Value, string? Help)
{
    public static HealthCheck Ok(string g, string n, string v) => new(g, n, "ok", v, null);
    public static HealthCheck Warn(string g, string n, string v, string? help = null) => new(g, n, "warn", v, help);
    public static HealthCheck Fail(string g, string n, string v, string? help = null) => new(g, n, "fail", v, help);
    public static HealthCheck Info(string g, string n, string v) => new(g, n, "info", v, null);
}

public sealed class SystemHealthViewModel
{
    public IReadOnlyList<HealthCheck> Checks { get; init; } = [];
    public string TestEmailTo { get; init; } = "";
    public string? TestEmailResult { get; init; }
    public bool? TestEmailOk { get; init; }
    public DateTimeOffset CheckedAt { get; init; }
}

public sealed class MaintenanceViewModel
{
    public MaintenanceSwitch.State Switch { get; init; } = new(false, null, null, null);
    public bool OnInConfiguration { get; init; }
}

public sealed class CacheViewModel
{
    public IReadOnlyList<string> Items { get; init; } = [];
    public bool RedisConnected { get; init; }
}

public sealed class SecurityViewModel
{
    public bool RequireEmailCode { get; init; }
    public string MainAdminEmail { get; init; } = "";
    public IReadOnlyList<string> AllowedIpRanges { get; init; } = [];
    public string? YourIp { get; init; }
    public IReadOnlyList<AdminSignInAttempt> Attempts { get; init; } = [];
}
