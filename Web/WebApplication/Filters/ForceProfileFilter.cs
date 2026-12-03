using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using iTutor.Web.Controllers;

namespace iTutor.Web.Filters;

/// <summary>
/// While the signed-in user's profile is incomplete (mobile number, names, gender, address, city, state or PIN),
/// every page redirects to the complete-profile screen. The account pages stay open so the user can save the details or sign out.
/// </summary>
public sealed class ForceProfileFilter : IAsyncActionFilter
{
    public const string ClaimType = "profile_required";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        var required = user.Identity?.IsAuthenticated == true && user.HasClaim(ClaimType, "true");

        if (required && context.Controller is not AccountController)
        {
            context.Result = new RedirectToActionResult(nameof(AccountController.CompleteProfile), "Account", null);
            return;
        }

        await next();
    }
}
