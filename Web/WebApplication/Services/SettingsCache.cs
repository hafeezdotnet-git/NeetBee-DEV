using iTutor.Common.Caching;

namespace iTutor.Web.Services;

/// <summary>Redis keys for the settings tables the web app caches. Saving a table removes its key.</summary>
public static class WebCacheKeys
{
    public const string SidebarLinks = "settings:sidebar-links";
    public const string PaymentPlans = "settings:payment-plans";
    public const string Offers = "settings:offers";
    public const string EmailProvider = "settings:email-provider";
    public const string MessagingProvider = "settings:messaging-provider";
    public const string EmailTemplates = "settings:email-templates";
    public const string SyllabusChapters = "settings:syllabus-chapters";
    public const string PlanLinks = "settings:plan-links";
    public const string WelcomePage = "settings:welcome-page";
    public const string CheckoutTerms = "settings:checkout-terms";

    public static string EmailTemplate(int id) => $"settings:email-template:{id}";

    /// <summary>
    /// How long a settings table stays cached. Saving it on an Admin page clears it at once; the lifetime only matters
    /// for changes made straight in the database (re-run a script, or restart the app, to see those sooner).
    /// </summary>
    public static readonly TimeSpan SettingsLifetime = TimeSpan.FromMinutes(10);

    /// <summary>The NEET syllabus chapters change only through Database scripts.</summary>
    public static readonly TimeSpan SyllabusLifetime = TimeSpan.FromHours(6);
}

/// <summary>
/// Loads the configuration tables into Redis when the web app starts: sidebar links, payment plans, email and
/// SMS/WhatsApp provider settings (never the password or auth token), email templates and the syllabus chapters.
/// A table that cannot be read (for example its script has not been run yet) is logged and skipped.
/// </summary>
public sealed class SettingsCacheWarmer(
    INeetBeeCache cache,
    SidebarLinkStore sidebarLinks,
    PaymentPlanStore paymentPlans,
    ProviderSettingsStore providers,
    EmailTemplateStore emailTemplates,
    PlannerRepository planner,
    ILogger<SettingsCacheWarmer> logger) : ICacheWarmer
{
    public string Name => "Configuration tables";

    public async Task WarmAsync(CancellationToken cancellationToken)
    {
        var loads = new (string Name, string Key, Func<Task> Load)[]
        {
            ("Sidebar links", WebCacheKeys.SidebarLinks, () => sidebarLinks.GetAllAsync(cancellationToken)),
            ("Payment plans", WebCacheKeys.PaymentPlans, () => paymentPlans.ListAsync(cancellationToken)),
            ("Email provider settings", WebCacheKeys.EmailProvider, () => providers.GetEmailAsync(cancellationToken)),
            ("SMS / WhatsApp provider settings", WebCacheKeys.MessagingProvider, () => providers.GetMessagingAsync(cancellationToken)),
            ("Email templates", WebCacheKeys.EmailTemplates, () => emailTemplates.ListAsync(cancellationToken)),
            ("Syllabus chapters", WebCacheKeys.SyllabusChapters, () => planner.GetCatalogueAsync(cancellationToken))
        };

        var failed = 0;
        foreach (var (name, key, load) in loads)
        {
            try
            {
                await cache.RemoveAsync(key, cancellationToken);   // start from the database, not an old copy
                await load();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger.LogWarning(ex, "Configuration cache: {Name} could not be loaded; it loads on first use instead.", name);
            }
        }

        // Every table failing means the database is not reachable yet: let the warm-up service retry.
        if (failed == loads.Length)
            throw new InvalidOperationException("No configuration table could be loaded. Is SQL Server running?");
    }
}
