using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using iTutor.Web.Services;

namespace iTutor.Web.Filters;

/// <summary>
/// Blocks member pages that the member's plan does not include (Admin > Plan Links), even when the address is typed
/// or bookmarked. A page opens a "Unlock this page" screen with the plans that include it; data calls from such a
/// page get 403. Pages without a menu link, and Plans/Checkout/Settings/Help, are always open.
/// </summary>
public sealed class PlanAccessFilter(PlanAccessService access, ILogger<PlanAccessFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true)
        {
            await next();
            return;
        }

        var controller = context.RouteData.Values["controller"]?.ToString();
        var action = context.RouteData.Values["action"]?.ToString();
        var plan = await access.GetAsync(http.User, http.RequestAborted);
        var blockedBy = plan.BlockedBy(controller, action);
        if (blockedBy is null)
        {
            await next();
            return;
        }

        logger.LogInformation("Plan access: {UserName} ({Plan}) was stopped at {Controller}/{Action} ({LinkId})",
            http.User.Identity?.Name, plan.PlanCode, controller, action, blockedBy.Id);

        var wantsPage = HttpMethods.IsGet(http.Request.Method)
                        && !string.Equals(http.Request.Headers.XRequestedWith, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)
                        && !http.Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
        if (!wantsPage)
        {
            context.Result = new ObjectResult(new { error = $"Your plan does not include {blockedBy.Name}.", upgrade = "/Study/Pricing" })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        // Home for a member without a paid plan is the Welcome page; anything else shows what to unlock.
        context.Result = string.Equals(controller, "Dashboard", StringComparison.OrdinalIgnoreCase) && plan.PlanCode == PlanLinkStore.FreeCode
            ? new RedirectToActionResult("Welcome", "Study", null)
            : new RedirectToActionResult("Locked", "Study", new { page = blockedBy.Id });
    }
}
