using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using iTutor.Common.Architecture;
using iTutor.Web;
using iTutor.Web.Architecture;
using iTutor.Web.Controllers;
using iTutor.Web.Filters;
using iTutor.Web.Logging;
using iTutor.Web.Services;
using Serilog;
using Serilog.Context;

// Fully qualified so the call does not depend on any local type or namespace name.
var builder = global::Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(args);

// ---- Logging (console + logs\web-<date>.log, levels from appsettings "Serilog") ----
builder.AddNeetBeeLogging("web");

// ---- Architecture ("Architecture:EnableThreeTier"): Y = three-tier, anything else = the existing architecture ----
var architecture = ArchitectureSettings.From(builder.Configuration);
var threeTier = architecture.Mode == ArchitectureMode.ThreeTier;
var configuredJwtSigningKey = builder.Configuration["Authentication:Jwt:SigningKey"];
Log.Information(
    "Startup configuration: environment={Environment}; contentRoot={ContentRoot}; architecture={Architecture}; architectureSettingPresent={ArchitectureSettingPresent}; connectionStringConfigured={ConnectionStringConfigured}; jwtSigningKeyConfigured={JwtSigningKeyConfigured}; jwtSigningKeyLength={JwtSigningKeyLength}",
    builder.Environment.EnvironmentName,
    builder.Environment.ContentRootPath,
    architecture.Mode,
    !string.IsNullOrWhiteSpace(architecture.ConfiguredValue),
    !string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("NeetBee")),
    !string.IsNullOrWhiteSpace(configuredJwtSigningKey),
    configuredJwtSigningKey?.Length ?? 0);

// Site root holding the static NEET BEE pages (index.html, css, js, assets, login).
// Default: this project folder (backend\WebApplication).
var configuredRoot = builder.Configuration["Site:RootPath"] ?? ".";
var siteRoot = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, configuredRoot));

if (!Directory.Exists(siteRoot))
    throw new InvalidOperationException($"Site:RootPath does not exist: {siteRoot}");

var siteFiles = new SiteFileProvider(siteRoot);

var secureCookies = builder.Configuration.GetValue<bool>("Session:SecureCookies");

// Gmail (Google) sign-in. The client ID and secret come from user secrets or environment variables,
// never from source control. Without them the Gmail buttons show a message instead of starting Google sign-in.
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
var googleEnabled = !string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret);

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<iTutor.Web.Filters.ForcePasswordChangeFilter>();
    options.Filters.Add<iTutor.Web.Filters.ForceProfileFilter>();
    // Member pages the member's plan does not include (Admin > Plan Links) are blocked, not just hidden from the menu.
    options.Filters.Add<iTutor.Web.Filters.PlanAccessFilter>();
}).UseServiceControllers(threeTier);

// Lets the gateway handler below read the current request's correlation ID.
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CorrelationIdHandler>();
builder.Services.AddHttpClient<iTutor.Web.Services.IAiawaazSpeechService, iTutor.Web.Services.AiawaazSpeechService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Aiawaaz:BaseUrl"] ?? "https://app.aiawaaz.io/");
    client.Timeout = TimeSpan.FromMinutes(2);
});

// Learning progress for the dashboard. Returns empty progress until a progress store is connected.
builder.Services.AddScoped<IStudentProgressService, StudentProgressService>();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<iTutor.Web.Services.QuestionCache>();

// Redis cache ("Redis" section; memory and SQL are used when Redis is down). When the app starts it loads the
// question bank and the configuration tables (sidebar, payment plans, provider settings, templates, syllabus).
iTutor.Common.Caching.CachingServiceCollectionExtensions.AddNeetBeeCache(builder.Services, builder.Configuration);
iTutor.Common.Caching.CachingServiceCollectionExtensions.AddQuestionCatalog(builder.Services);
builder.Services.AddSingleton<iTutor.Common.Caching.ICacheWarmer>(sp => sp.GetRequiredService<iTutor.Web.Services.QuestionCache>());
iTutor.Common.Caching.CachingServiceCollectionExtensions.AddCacheWarmer<iTutor.Web.Services.SettingsCacheWarmer>(builder.Services);

// Plan check for the "Go Premium" button in the header (dbo.UserPlans).
builder.Services.AddScoped<IUserPlanService, UserPlanService>();
// Which sidebar links each payment plan shows, and the Welcome page text (Admin > Plan Links).
builder.Services.AddScoped<iTutor.Web.Services.PlanLinkStore>();

// Study Planner (Database\038_study_planner.sql): plans, schedule generation and progress, per member.
builder.Services.AddSingleton<iTutor.Web.Services.PlannerClock>();
builder.Services.AddScoped<iTutor.Web.Services.PlannerRepository>();
builder.Services.AddScoped<iTutor.Web.Services.IPlannerService, iTutor.Web.Services.PlannerService>();

// Helpdesk tickets for students, kept as JSON with screenshots under App_Data/helpdesk.
builder.Services.AddSingleton<IHelpDeskTicketStore, HelpDeskTicketStore>();
builder.Services.AddScoped<iTutor.Web.Services.AdminMessageStore>();
builder.Services.AddScoped<iTutor.Web.Services.AdminSubUserStore>();
// Emailed sign-in code (OTP) for every admin portal login: main admin, Admin, Staff and Sub-admin users.
builder.Services.AddScoped<iTutor.Web.Services.AdminLoginOtpService>(); // state lives in IMemoryCache
builder.Services.AddScoped<iTutor.Web.Services.UserCreatedEmailService>();
builder.Services.AddScoped<iTutor.Web.Services.EmailRecipientStore>();
builder.Services.AddScoped<iTutor.Web.Services.SidebarLinkStore>();
builder.Services.AddScoped<iTutor.Web.Services.EmailTemplateStore>();
builder.Services.AddScoped<iTutor.Web.Services.PaymentPlanStore>();
// Admin > Payments: payment list, member search, recording payments and reports.
builder.Services.AddScoped<iTutor.Web.Services.PaymentAdminStore>();
builder.Services.AddScoped<iTutor.Web.Services.CheckoutTermsStore>();
builder.Services.AddScoped<iTutor.Web.Services.PlanAccessService>();
builder.Services.AddScoped<iTutor.Web.Services.MemberPlanStore>();
builder.Services.AddScoped<iTutor.Web.Services.ProviderSettingsStore>();
builder.Services.AddScoped<iTutor.Web.Services.RevisionLessonStore>();
// Performance Test / Mock Test history (Database\040_test_attempts.sql).
builder.Services.AddScoped<iTutor.Web.Services.TestAttemptStore>();
// Member ratings and comments (Database\042_feedback.sql).
builder.Services.AddScoped<iTutor.Web.Services.FeedbackStore>();
// Offers and ads, managed in Admin > Offers & Ads (Database\043_offers.sql).
builder.Services.AddScoped<iTutor.Web.Services.OfferStore>();
builder.Services.AddScoped<iTutor.Web.Services.WhatsAppStore>();
builder.Services.AddHttpClient<iTutor.Web.Services.WhatsAppClient>(client =>
{
    client.BaseAddress = new Uri("https://graph.facebook.com/");
    client.Timeout = TimeSpan.FromSeconds(20);
});

// Accounts, tutorial and email: in this process (three-tier) or over HTTP (existing architecture).
try
{
    if (threeTier) builder.Services.AddThreeTierServices(builder.Configuration);
    else builder.Services.AddRemoteServices(builder.Configuration);
}
catch (Exception ex)
{
    Log.Fatal(ex, "Startup failed while registering services for architecture {Architecture}", architecture.Mode);
    throw;
}

// The access and refresh tokens live inside this encrypted, HttpOnly cookie. JavaScript never sees them.
var authBuilder = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "neetbee.session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = false;
        options.Events.OnValidatePrincipal = RefreshSessionIfNeededAsync;
    })
    // Short-lived cookie that holds the Google sign-in result until the Gmail callback finishes.
    .AddCookie(AccountController.ExternalScheme)
    // Admin sign-in: its own cookie, so an admin session never signs a user in or out.
    .AddCookie(iTutor.Web.Controllers.AdminController.Scheme, options =>
    {
        options.Cookie.Name = "neetbee.admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Admin/Login";
        options.AccessDeniedPath = "/Admin/Login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
    });

if (threeTier) authBuilder.AddServiceApiTokens(builder.Configuration);

if (googleEnabled)
{
    // Google sends the user back to /signin-google. SaveTokens keeps the Google access token,
    // which the auth service uses to ask Google who the user is.
    authBuilder.AddGoogle(options =>
    {
        options.ClientId = googleClientId!;
        options.ClientSecret = googleClientSecret!;
        options.CallbackPath = "/signin-google";
        options.SignInScheme = AccountController.ExternalScheme;
        options.SaveTokens = true;

        // The user cancelled at Google, or the sign-in expired: go back to the login page with a message
        // instead of showing the System Error page.
        options.Events.OnRemoteFailure = context =>
        {
            context.HttpContext.RequestServices.GetRequiredService<ILogger<AccountController>>()
                .LogWarning("Google sign-in did not complete: {Failure}", context.Failure?.Message);
            context.Response.Redirect("/Account/GoogleFailed");
            context.HandleResponse();
            return Task.CompletedTask;
        };
    });
}

// Admin permissions. The main admin has every claim; a sub user has only the features ticked when created.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminFull", policy => policy.RequireClaim("admin", "full"));
    options.AddPolicy("PermResetPassword", policy => policy.RequireClaim("perm", "reset"));
    options.AddPolicy("PermMessages", policy => policy.RequireClaim("perm", "messages"));
    options.AddPolicy("PermEmail", policy => policy.RequireClaim("perm", "email"));
});
// Admin sign-in settings (Admin:UserName and Admin:PasswordHash). Set them with user secrets or environment variables.
builder.Services.Configure<iTutor.Web.Models.AdminOptions>(builder.Configuration.GetSection(iTutor.Web.Models.AdminOptions.SectionName));

// Behind Azure App Service, the caller's address arrives in X-Forwarded-For. Only the last entry is used
// (the one Azure adds), so a caller cannot fake an approved address by sending their own header.
// X-Forwarded-Proto tells the app that the visitor used https. Without it, the return address sent to Google
// would start with http:// and Google would reject the sign-in (redirect_uri_mismatch).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

if (threeTier)
    app.Logger.LogInformation("Architecture: three-tier. The gateway and the separate services are not used.");
else if (architecture.Mode == ArchitectureMode.Microservices)
    app.Logger.LogWarning("Architecture: microservices mode is not complete yet, so the existing architecture is used.");
else
    app.Logger.LogWarning("Architecture: existing. {Key} is '{Value}'; use Y for three-tier.",
        ArchitectureSettings.ConfigurationKey, architecture.ConfiguredValue);

// Where the daily log file goes (Admin > Error Log shows this and the recent warnings and errors).
foreach (var skipped in LoggingSetup.SkippedDirectories)
    app.Logger.LogWarning("Log files cannot be written to {Folder}", skipped);
if (LoggingSetup.ActiveLogDirectory is { } logFolder)
    app.Logger.LogInformation("Log files are written to {Folder}", logFolder);
else
    app.Logger.LogWarning("No folder could be written, so no log file is kept. Admin > Error Log still shows recent warnings and errors.");

// Correlation ID: one ID per web request. Reuses the caller's X-Correlation-Id if sane, otherwise creates one.
// Every log line written while the request runs carries it.
app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 64)
        correlationId = Guid.NewGuid().ToString("N");

    context.Items["CorrelationId"] = correlationId;
    context.Response.Headers["X-Correlation-Id"] = correlationId;

    using (LogContext.PushProperty("CorrelationId", correlationId))
    {
        await next();
    }
});

// Maintenance mode: when it is switched on (Admin > System Maintenance > Maintenance Mode, or App:SystemInMaintenance
// is "Y"), every request is served the maintenance page with 503, except the maintenance page itself, its image,
// /health, and the admin portal with the files it needs, so admins can still sign in and switch it off.
// Read per request, so a change takes effect at once.
MaintenanceSwitch.Initialize(app.Environment.ContentRootPath, app.Logger);
string[] maintenanceOpenPaths = ["/health", "/Admin", "/css", "/js", "/img", "/assets", "/Account/NewCaptcha"];
app.Use(async (context, next) =>
{
    if (MaintenanceController.IsEnabled(context.RequestServices.GetRequiredService<IConfiguration>()))
    {
        var path = context.Request.Path;
        if (!maintenanceOpenPaths.Any(open => path.StartsWithSegments(open, StringComparison.OrdinalIgnoreCase))
            && !path.StartsWithSegments(MaintenanceController.PagePath)
            && !MaintenanceController.IsMaintenanceImage(path))
        {
            context.Request.Path = MaintenanceController.PagePath;
            context.Request.QueryString = QueryString.Empty;
        }
    }

    await next();
});

app.UseExceptionHandler("/error");
// Error status codes with no body (404 and so on) show the same "System Error" page as exceptions.
app.UseStatusCodePagesWithReExecute("/error");

// Public static site. Each site folder is mapped directly so its URLs match the static site
// (/css/style.css, /js/main.js, /assets/..., /login/index.html).
// Client address from X-Forwarded-For, then the admin IP allow-list (AdminAccess:AllowedIpRanges).
app.UseForwardedHeaders();
app.UseMiddleware<AdminIpRestrictionMiddleware>();

app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = siteFiles });

foreach (var folder in new[] { "css", "js", "assets", "login" })
{
    var folderPath = Path.Combine(siteRoot, folder);
    if (Directory.Exists(folderPath))
    {
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(folderPath),
            RequestPath = $"/{folder}"
        });
    }
}

// Top-level site HTML pages (index.html, about.html, ...), see SiteFileProvider.
app.UseStaticFiles(new StaticFileOptions { FileProvider = siteFiles });

// Web app assets (wwwroot\css\app.css). Requests not found above fall through to here.
// version.json (written by the deployment workflow) must never be cached, so the footer always shows
// the version that is actually deployed.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        if (string.Equals(context.File.Name, "version.json", StringComparison.OrdinalIgnoreCase))
        {
            var headers = context.Context.Response.Headers;
            headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
            headers.Pragma = "no-cache";
            headers.Expires = "0";
        }
    }
});

// One summary line per page request: method, path, status code and elapsed time.
app.UseSerilogRequestLogging();

app.UseRouting();
if (threeTier) app.UseServiceApi();
app.UseAuthentication();
if (threeTier) app.UseServiceApiIdentity();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", site = "NEET BEE" }));

if (threeTier)
    app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "NEET BEE API" }));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.Run();

// Runs on every request that carries the session cookie. Refreshes the access token shortly before it
// expires, using the refresh token. If refresh fails, the user is signed out.
static async Task RefreshSessionIfNeededAsync(CookieValidatePrincipalContext context)
{
    var properties = context.Properties;

    var expiresText = properties.GetTokenValue("expires_at");
    if (DateTimeOffset.TryParse(expiresText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiresAt)
        && expiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
    {
        return;
    }

    var refreshToken = properties.GetTokenValue("refresh_token");
    if (string.IsNullOrEmpty(refreshToken))
    {
        context.RejectPrincipal();
        return;
    }

    var gateway = context.HttpContext.RequestServices.GetRequiredService<IIdentityClient>();
    var refreshed = await gateway.RefreshAsync(refreshToken, context.HttpContext.RequestAborted);

    if (!refreshed.Ok || refreshed.Value is null)
    {
        context.RejectPrincipal();
        return;
    }

    properties.StoreTokens(SessionTokens.From(refreshed.Value, DateTimeOffset.UtcNow));
    context.ShouldRenew = true;
}
