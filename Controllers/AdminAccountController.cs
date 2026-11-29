using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin sign-in and sign-out. The URLs are /Admin/Login and /Admin/Logout.</summary>
[Route("Admin/[action]")]
public sealed class AdminAccountController(IOptions<AdminOptions> options, ILogger<AdminAccountController> logger) : Controller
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
    public async Task<IActionResult> Login(AdminLoginForm model)
    {
        if (!ModelState.IsValid)
        {
            return View(LoginView, model);
        }

        var admin = options.Value;
        if (string.IsNullOrWhiteSpace(admin.UserName) || string.IsNullOrWhiteSpace(admin.PasswordHash))
        {
            logger.LogWarning("Admin sign-in attempted but the Admin section is not configured");
            ModelState.AddModelError(string.Empty, "Admin sign-in is not set up yet. Ask the site owner to configure it.");
            return View(LoginView, model);
        }

        // Check both before deciding, so a wrong user name takes the same time as a wrong password.
        var nameMatches = string.Equals(model.UserName.Trim(), admin.UserName, StringComparison.OrdinalIgnoreCase);
        var passwordMatches = AdminPasswordHasher.Verify(model.Password, admin.PasswordHash);
        if (!(nameMatches && passwordMatches))
        {
            logger.LogWarning("Admin sign-in failed for {UserName}", model.UserName);
            ModelState.AddModelError(string.Empty, "Incorrect admin user name or password.");
            model.Password = "";
            return View(LoginView, model);
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, admin.UserName!), new Claim(ClaimTypes.Role, "Admin")],
            AdminController.Scheme);

        await HttpContext.SignInAsync(AdminController.Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties
        {
            IsPersistent = false,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
            AllowRefresh = false
        });

        logger.LogInformation("Admin signed in");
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
}
