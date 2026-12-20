using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Create, enable and remove admin users. Only the main admin can manage them.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin", Policy = "AdminFull")]
[Route("Admin/SubUsers")]
public sealed class AdminSubUsersController(
    AdminSubUserStore store,
    UserCreatedEmailService welcome,
    IOptions<AdminOptions> admin,
    ILogger<AdminSubUsersController> logger) : Controller
{
    private static readonly Regex UserNamePattern = new(@"^[A-Za-z0-9._-]{3,64}$");
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$");
    public static readonly string[] AllowedRoles = ["Admin", "Staff", "Sub-admin"];

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Sub Users";
        ViewData["Active"] = "subusers";
        return View(await store.ListAsync(ct));
    }

    [HttpPost("Create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        string? userName,
        string? email,
        string? password,
        string? role,
        bool canResetPassword,
        bool canMessages,
        bool canEmailUsers,
        CancellationToken ct)
    {
        var name = (userName ?? string.Empty).Trim();
        var address = (email ?? string.Empty).Trim();

        if (!UserNamePattern.IsMatch(name))
            return Failed("User name must be 3 to 64 letters, numbers, dots, dashes or underscores.");
        if (string.Equals(name, admin.Value.UserName, StringComparison.OrdinalIgnoreCase))
            return Failed("That user name is reserved for the main admin.");
        if (address.Length > 254 || !EmailPattern.IsMatch(address))
            return Failed("Enter a valid email address. The welcome email is sent there.");
        if (string.IsNullOrEmpty(password) || password.Length < 8 || password.Length > 128)
            return Failed("Password must be 8 to 128 characters.");

        var roleName = AllowedRoles.FirstOrDefault(r => string.Equals(r, role?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (roleName is null)
            return Failed("Choose Admin, Staff or Sub-admin.");

        // Admin has every feature. Staff and Sub-admin get only the ticked features.
        var full = roleName == "Admin";
        var reset = full || canResetPassword;
        var messages = full || canMessages;
        var emailUsers = full || canEmailUsers;
        if (!(reset || messages || emailUsers))
            return Failed("Tick at least one feature for this user.");

        try
        {
            await store.CreateAsync(name, address, AdminPasswordHasher.Hash(password), roleName, reset, messages, emailUsers,
                User.Identity?.Name ?? "admin", ct);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return Failed($"The user name \"{name}\" already exists.");
        }

        var features = full
            ? "Every admin page"
            : string.Join(", ", new[]
            {
                reset ? "Password reset" : null,
                messages ? "Messages" : null,
                emailUsers ? "Send email to users" : null
            }.Where(f => f is not null));

        // Always the public address, whichever server sends the email: https://www.neetbee.com/Admin/Login
        var loginUrl = UserCreatedEmailService.Link("/Admin/Login");
        var sent = await welcome.SendAsync(
            UserCreatedEmailService.TemplateFor(roleName),
            address,
            new Dictionary<string, string>
            {
                ["UserName"] = name,
                ["Role"] = roleName,
                ["Features"] = features,
                ["LoginUrl"] = loginUrl
            },
            ct);

        logger.LogInformation("Admin user created: {UserName} ({Role}), welcome email sent: {Sent}", name, roleName, sent.Failed == 0);

        TempData["SubUserMessage"] = sent.Failed == 0
            ? $"{roleName} user \"{name}\" was created and a welcome email was sent to {address}."
            : $"{roleName} user \"{name}\" was created, but the welcome email was not sent. {sent.Error}".Trim();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("Toggle/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        await store.SetActiveAsync(id, active, ct);
        TempData["SubUserMessage"] = active ? "User enabled." : "User disabled. They can no longer sign in.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("Delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var removed = await store.DeleteAsync(id, ct);
        TempData[removed ? "SubUserMessage" : "SubUserError"] = removed ? "User removed." : "That user no longer exists.";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Failed(string message)
    {
        TempData["SubUserError"] = message;
        return RedirectToAction(nameof(Index));
    }
}
