using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin pages. Only a signed-in admin can open them. Sign-in and sign-out are in AdminAccountController.</summary>
[Authorize(AuthenticationSchemes = Scheme, Roles = "Admin")]
public sealed class AdminController(GatewayClient gateway, ILogger<AdminController> logger) : Controller
{
    /// <summary>The admin sign-in cookie scheme. Registered in Program.cs.</summary>
    public const string Scheme = "AdminCookie";

    /// <summary>Password the helpdesk sets on an admin reset. The user must change it at next sign-in.</summary>
    public const string TemporaryPassword = "NeetBee@123";

    [HttpGet]
    public IActionResult Dashboard()
    {
        Page("Admin Dashboard", "dashboard");
        return View();
    }

    [HttpGet]
    public IActionResult EmailToUsers() => Section("Email to Users", "email");

    [HttpGet]
    public IActionResult MessageTemplates() => Section("Manage Message Templates", "templates");

    [HttpGet]
    public IActionResult Users() => Section("Users", "users");

    [HttpGet]
    public IActionResult ChangePassword() => Section("Change Password", "password");

    [HttpGet]
    public IActionResult Reports() => Section("Reports & Analytics", "reports");

    [HttpGet]
    public IActionResult Settings() => Section("Settings", "settings");

    /// <summary>Reset Password screen: search a user, then reset their password.</summary>
    [HttpGet]
    public IActionResult ResetPassword()
    {
        Page("Reset User Password", "reset");
        return View(new AdminResetViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SearchUsers(string? query, CancellationToken ct)
    {
        Page("Reset User Password", "reset");
        var model = new AdminResetViewModel { Query = (query ?? string.Empty).Trim() };

        if (model.Query.Length < 3)
        {
            model.Error = "Enter at least 3 characters of an email address or mobile number.";
            return View("ResetPassword", model);
        }

        var search = await gateway.AdminSearchUsersAsync(model.Query, ct);
        if (!search.Ok)
        {
            model.Error = search.Error ?? "Search failed. Please try again.";
        }
        else
        {
            model.Results = search.Value;
            if (search.Value is null || search.Value.Count == 0)
                model.Error = "No user found for that email or mobile number.";
        }

        return View("ResetPassword", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetUserPassword(int userId, string userName, string? query, CancellationToken ct)
    {
        Page("Reset User Password", "reset");
        var model = new AdminResetViewModel { Query = query ?? string.Empty };

        var reset = await gateway.AdminResetPasswordAsync(userId, TemporaryPassword, ct);
        if (!reset.Ok)
        {
            model.Error = reset.Error ?? "Password not reset. Please try again.";
        }
        else
        {
            model.ResetUserName = userName;
            model.TemporaryPassword = TemporaryPassword;
            logger.LogInformation("Admin reset the password for user {UserId}", userId);
        }

        return View("ResetPassword", model);
    }

    private void Page(string title, string active)
    {
        ViewData["Title"] = title;
        ViewData["Active"] = active;
    }

    private ViewResult Section(string title, string active)
    {
        Page(title, active);
        ViewData["Description"] = "This page is coming soon.";
        return View("Section");
    }
}
