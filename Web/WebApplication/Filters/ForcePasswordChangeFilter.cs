using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using iTutor.Web.Controllers;

namespace iTutor.Web.Filters;

/// <summary>
/// While the signed-in user has the must-change-password claim, every page redirects to the
/// change-password screen. The account pages stay open so the user can still sign out.
/// </summary>
public sealed class ForcePasswordChangeFilter : IAsyncActionFilter
{
    public const string ClaimType = "must_change_password";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        var mustChange = user.Identity?.IsAuthenticated == true && user.HasClaim(ClaimType, "true");

        if (mustChange && context.Controller is not AccountController)
        {
            context.Result = new RedirectToActionResult(nameof(AccountController.ForceChangePassword), "Account", null);
            return;
        }

        await next();
    }
}
