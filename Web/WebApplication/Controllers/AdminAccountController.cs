using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin sign-in and sign-out. The URLs are /Admin/Login and /Admin/Logout.</summary>
[Route("Admin/[action]")]
public sealed class AdminAccountController(
    IOptions<AdminOptions> options,
    AdminSubUserStore subUsers,
    ILogger<AdminAccountController> logger) : Controller
{
    private const string LoginView = "~/Views/Admin/Login.cshtml";

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Login()
    {
        var current = await HttpContext.AuthenticateAsync(AdminController.Scheme);
        if (current.Succeeded && current.Principal?.IsInRole("Admin") == true)
        {
            return RedirectToAction("Dashboard", "Admin");
        }

        return View(LoginView, new AdminLoginForm());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(AdminLoginForm model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(LoginView, model);
        }

        var admin = options.Value;
        var typedName = model.UserName.Trim();
        var adminConfigured = !string.IsNullOrWhiteSpace(admin.UserName) && !string.IsNullOrWhiteSpace(admin.PasswordHash);

        List<Claim>? claims = null;

        // The main admin comes from configuration and has every permission.
        if (adminConfigured
            && string.Equals(typedName, admin.UserName, StringComparison.OrdinalIgnoreCase)
            && AdminPasswordHasher.Verify(model.Password, admin.PasswordHash))
        {
            claims =
            [
                new Claim(ClaimTypes.Name, admin.UserName!),
                new Claim(ClaimTypes.Role, "Admin"),
                new Claim("admin", "full"),
                .. PermissionClaims(reset: true, messages: true, email: true)
            ];
        }
        else
        {
            // A sub user gets only the features ticked when the account was created.
            AdminSubUserLogin? sub = null;
            try
            {
                sub = await subUsers.FindForLoginAsync(typedName, ct);
            }
            catch (SqlException ex)
            {
                logger.LogError(ex, "Could not read the sub user table during admin sign-in");
            }

            if (sub is { IsActive: true } && AdminPasswordHasher.Verify(model.Password, sub.PasswordHash))
            {
                claims =
                [
                    new Claim(ClaimTypes.Name, sub.UserName),
                    new Claim(ClaimTypes.Role, "Admin"),
                    .. PermissionClaims(sub.CanResetPassword, sub.CanMessages, sub.CanEmailUsers)
                ];
                if (sub.Role == "Admin")
                {
                    claims.Add(new Claim("admin", "full"));
                    claims.AddRange(PermissionClaims(true, true, true));
                }
            }
        }

        if (claims is null)
        {
            if (!adminConfigured)
            {
                logger.LogWarning("Admin sign-in attempted but the Admin section is not configured");
            }

            logger.LogWarning("Admin sign-in failed for {UserName}", typedName);
            ModelState.AddModelError(string.Empty, "Incorrect admin user name or password.");
            model.Password = "";
            return View(LoginView, model);
        }

        var identity = new ClaimsIdentity(claims, AdminController.Scheme);
        await HttpContext.SignInAsync(AdminController.Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties
        {
            IsPersistent = false,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
            AllowRefresh = false
        });

        logger.LogInformation("Admin signed in: {UserName}", typedName);
        return RedirectToAction("Dashboard", "Admin");
    }

    [HttpPost]
    [Authorize(AuthenticationSchemes = AdminController.Scheme)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(AdminController.Scheme);
        logger.LogInformation("Admin signed out");
        return RedirectToAction(nameof(Login));
    }

    private static IEnumerable<Claim> PermissionClaims(bool reset, bool messages, bool email)
    {
        if (reset) yield return new Claim("perm", "reset");
        if (messages) yield return new Claim("perm", "messages");
        if (email) yield return new Claim("perm", "email");
    }
}
