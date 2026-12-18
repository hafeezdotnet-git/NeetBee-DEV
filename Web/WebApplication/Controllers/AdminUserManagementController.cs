using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Common.Validation;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>User Management: search a user, view details, lock or unlock, reset password, delete, and create users.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin", Policy = "AdminFull")]
[Route("Admin/UserManagement")]
public sealed class AdminUserManagementController(IIdentityClient gateway, ILogger<AdminUserManagementController> logger) : Controller
{
    private static readonly string[] SearchBy = ["email", "userid", "mobile"];
    private static readonly Regex UserNamePattern = new(@"^[a-z0-9._-]{3,64}$");
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$");

    [HttpGet]
    public async Task<IActionResult> Index(string? by, string? query, CancellationToken ct)
    {
        ViewData["Title"] = "User Management";
        ViewData["Active"] = "usermgmt";

        var searchBy = by is not null && SearchBy.Contains(by) ? by : "email";
        var text = (query ?? string.Empty).Trim();
        ViewData["By"] = searchBy;
        ViewData["Query"] = text;

        IReadOnlyList<ManagedUser> results = [];
        if (text.Length > 0)
        {
            if (searchBy == "userid" && !int.TryParse(text, out _))
            {
                ViewData["Error"] = "User ID must be a number.";
            }
            else
            {
                var found = await gateway.ManageSearchAsync(searchBy, text, ct);
                if (found.Ok) results = found.Value ?? [];
                else ViewData["Error"] = found.Error ?? "Search failed. Try again.";
            }
        }

        return View(results);
    }

    [HttpPost("Action/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Action(int id, string? action, string? newPassword, string? by, string? query, CancellationToken ct)
    {
        GatewayResult<bool> outcome;
        string success;

        switch (action)
        {
            case "lock":
                outcome = await gateway.ManageSetActiveAsync(id, false, ct);
                success = "Account locked. The user cannot sign in until it is unlocked.";
                break;
            case "unlock":
                outcome = await gateway.ManageSetActiveAsync(id, true, ct);
                success = "Account unlocked.";
                break;
            case "reset":
                if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 8 || newPassword.Length > 128)
                    return Back(by, query, "Enter a temporary password of 8 to 128 characters to reset.");
                outcome = await gateway.AdminResetPasswordAsync(id, newPassword, ct);
                success = "Password reset. The user must choose a new password at sign-in.";
                break;
            case "delete":
                outcome = await gateway.ManageDeleteAsync(id, ct);
                success = "User deleted.";
                break;
            default:
                return Back(by, query, "Choose an action first.");
        }

        logger.LogInformation("Admin user action {Action} on user {UserId}: {Result}", action, id, outcome.Ok ? "ok" : outcome.Error);

        if (outcome.Ok)
        {
            TempData["UserSaved"] = success;
            return RedirectToAction(nameof(Index), new { by, query });
        }
        return Back(by, query, outcome.Error ?? "The action could not be done.");
    }

    [HttpPost("Create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? userName, string? email, string? mobile, string? password, CancellationToken ct)
    {
        var name = (userName ?? string.Empty).Trim().ToLowerInvariant();
        var address = (email ?? string.Empty).Trim().ToLowerInvariant();
        var digits = string.Empty;
        var mobileError = string.IsNullOrWhiteSpace(mobile) ? null : ProfileRules.ValidateMobile(mobile, out digits);

        if (!UserNamePattern.IsMatch(name))
            return Back(null, null, "User name must be 3 to 64 letters, numbers, dots, dashes or underscores.");
        if (!EmailPattern.IsMatch(address))
            return Back(null, null, "Enter a valid email address.");
        if (mobileError is not null)
            return Back(null, null, mobileError + " Or leave it empty.");
        if (string.IsNullOrEmpty(password) || password.Length < 8 || password.Length > 128)
            return Back(null, null, "Temporary password must be 8 to 128 characters.");

        var outcome = await gateway.ManageCreateAsync(name, address, digits.Length == 0 ? null : digits, password, ct);
        if (!outcome.Ok)
            return Back(null, null, outcome.Error ?? "The user could not be created.");

        TempData["UserSaved"] = $"User \"{name}\" was created. They must choose a new password at first sign-in.";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Back(string? by, string? query, string error)
    {
        TempData["UserError"] = error;
        return RedirectToAction(nameof(Index), new { by, query });
    }
}
