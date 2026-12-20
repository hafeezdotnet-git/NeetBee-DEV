using System.Security.Claims;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Decides whether a member's plan includes a page, using Admin > Plan Links (dbo.SidebarLinkPlans).
/// A page belongs to the menu link with the same controller and action (or to the link a related action belongs to,
/// e.g. Study/StartMockTest belongs to Mock Tests). Pages without a menu link are always open.
/// Used by <see cref="iTutor.Web.Filters.PlanAccessFilter"/> to block pages, and by the header to hide links.
/// </summary>
public sealed class PlanAccessService(
    SidebarLinkStore links, PlanLinkStore planLinks, IUserPlanService userPlans, ILogger<PlanAccessService> logger)
{
    /// <summary>Pages every signed-in member can open whatever their plan (so nobody is ever locked out of paying or their settings).</summary>
    private static readonly HashSet<string> AlwaysOpen = new(StringComparer.OrdinalIgnoreCase)
    {
        "Study/Welcome", "Study/Pricing", "Study/Checkout", "Study/Locked",
        "Study/Settings", "Study/SaveProfile", "Study/HelpSupport", "Study/MyPlans", "Study/PaymentResult"
    };

    /// <summary>Actions that belong to another page's menu link (data calls and follow-on pages).</summary>
    private static readonly Dictionary<string, string> BelongsTo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Study/VoiceQaProgress"] = "Study/VoiceQa",
        ["Study/VoiceQaProgressReset"] = "Study/VoiceQa",
        ["Study/StartMockTest"] = "Study/MockTests",
        ["Study/StartPerformanceTest"] = "Study/PerformanceTest",
        ["Study/TestAttempt"] = "Study/PerformanceTest"
    };

    /// <summary>Controllers whose other actions are separate pages (not part of one menu link).</summary>
    private static readonly HashSet<string> MultiPageControllers = new(StringComparer.OrdinalIgnoreCase) { "Study", "Dashboard", "Account", "Home" };

    private PlanAccess? _cached;

    /// <summary>The member's plan and what it opens (worked out once per request).</summary>
    public async Task<PlanAccess> GetAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        if (_cached is not null) return _cached;
        try
        {
            var plan = await userPlans.GetPlanCodeAsync(user, ct);
            var matrix = await planLinks.GetAsync(ct);
            var all = await links.GetAllAsync(ct);
            _cached = new PlanAccess(plan, matrix, all);
        }
        catch (SqlException ex)
        {
            // Never lock everyone out because the database is briefly unavailable: fall back to "everything open".
            logger.LogWarning(ex, "Plan access could not be worked out; pages stay open for this request");
            _cached = new PlanAccess(PlanLinkStore.FreeCode, null, []);
        }
        return _cached;
    }

    public sealed class PlanAccess(string planCode, PlanLinkMatrix? matrix, IReadOnlyList<SidebarLink> allLinks)
    {
        /// <summary>"free" or a plan code from Admin > Payment Plans.</summary>
        public string PlanCode { get; } = planCode;

        /// <summary>True when this member's plan includes the page.</summary>
        public bool Can(string? controller, string? action) => BlockedBy(controller, action) is null;

        /// <summary>Plan codes that include a link (empty = every plan).</summary>
        public IReadOnlyList<string> PlansFor(string linkId) =>
            matrix is not null && matrix.Plans.TryGetValue(linkId, out var plans) ? plans : [];

        private bool Shows(SidebarLink link) => PlanLinkStore.Shows(matrix, link.Id, PlanCode);

        /// <summary>
        /// The menu link that keeps this page from the member, or null when the page is open to them (or is not
        /// controlled by plans at all). If several links point at the same page, the page is open when the plan
        /// includes any of them.
        /// </summary>
        public SidebarLink? BlockedBy(string? controller, string? action)
        {
            if (matrix is null || string.IsNullOrEmpty(controller) || string.IsNullOrEmpty(action)) return null;
            var page = controller + "/" + action;
            if (AlwaysOpen.Contains(page)) return null;
            if (BelongsTo.TryGetValue(page, out var owner))
            {
                var parts = owner.Split('/');
                (controller, action) = (parts[0], parts[1]);
            }

            var exact = allLinks.Where(l => Same(l.Controller, controller) && Same(l.Action, action)).ToList();
            if (exact.Count == 0 && !MultiPageControllers.Contains(controller))
                exact = allLinks.Where(l => Same(l.Controller, controller)).ToList();   // e.g. every Planner page
            if (exact.Count == 0) return null;

            return exact.FirstOrDefault(Shows) is null ? exact[0] : null;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
