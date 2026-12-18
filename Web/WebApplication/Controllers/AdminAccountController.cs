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
    IIdentityClient gateway,
    ILogger<AdminAccountController> logger) : Controller
{
    private const string LoginView = "~/Views/Admin/Login.cshtml";
    private const string ChangePasswordView = "~/Views/Admin/ChangePassword.cshtml";

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Login(CancellationToken ct)
    {
        var current = await HttpContext.AuthenticateAsync(AdminController.Scheme);
        if (current.Succeeded && current.Principal?.IsInRole("Admin") == true)
        {
            return RedirectToAction("Dashboard", "Admin");
        }

        var form = new AdminLoginForm();
        await RefreshCaptchaAsync(form, ct);
        return View(LoginView, form);
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(AdminLoginForm model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await RefreshCaptchaAsync(model, ct);
            return View(LoginView, model);
        }

        // The security check comes first, so password guessing needs a solved challenge for every try.
        var captchaOk = await gateway.VerifyAdminCaptchaAsync(model.CaptchaId, model.CaptchaAnswer, ct);
        if (!captchaOk.Ok)
        {
            logger.LogWarning("Admin sign-in blocked by the security check: {Error}", captchaOk.Error);
            ModelState.AddModelError(string.Empty, captchaOk.Error ?? "The security check is incorrect or expired. Please try again.");
            await RefreshCaptchaAsync(model, ct);
            model.Password = "";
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
            await RefreshCaptchaAsync(model, ct);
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

    /// <summary>A CAPTCHA can be used once, so every new page and every failed try gets a fresh one.</summary>
    private async Task RefreshCaptchaAsync(AdminLoginForm model, CancellationToken ct)
    {
        var captcha = await gateway.GetCaptchaAsync(ct);
        ModelState.Remove(nameof(model.CaptchaId));
        ModelState.Remove(nameof(model.CaptchaAnswer));
        model.CaptchaId = captcha.Ok && captcha.Value is not null ? captcha.Value.Id : string.Empty;
        model.CaptchaImage = captcha.Ok && captcha.Value is not null ? captcha.Value.ImageData : string.Empty;
        model.CaptchaAnswer = string.Empty;
    }

    /// <summary>Change Password for the signed-in admin. The main admin's password is set in configuration, so only sub users can change it here.</summary>
    [HttpGet]
    [Authorize(AuthenticationSchemes = AdminController.Scheme)]
    public IActionResult ChangePassword()
    {
        ViewData["Title"] = "Change Password";
        ViewData["Active"] = "password";
        return View(ChangePasswordView, new AdminChangePasswordForm());
    }

    [HttpPost]
    [Authorize(AuthenticationSchemes = AdminController.Scheme)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(AdminChangePasswordForm model, CancellationToken ct)
    {
        ViewData["Title"] = "Change Password";
        ViewData["Active"] = "password";

        if (!ModelState.IsValid)
            return ChangePasswordFailed(model);

        var rule = PasswordRuleError(model.NewPassword);
        if (rule is not null)
        {
            ModelState.AddModelError(nameof(model.NewPassword), rule);
            return ChangePasswordFailed(model);
        }

        if (model.NewPassword != model.ConfirmPassword)
        {
            ModelState.AddModelError(nameof(model.ConfirmPassword), "The new passwords do not match.");
            return ChangePasswordFailed(model);
        }

        if (model.NewPassword == model.CurrentPassword)
        {
            ModelState.AddModelError(nameof(model.NewPassword), "Choose a password that is different from the current one.");
            return ChangePasswordFailed(model);
        }

        var name = User.Identity?.Name ?? string.Empty;
        var admin = options.Value;
        if (!string.IsNullOrWhiteSpace(admin.UserName) && string.Equals(name, admin.UserName, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(string.Empty, "The main admin password is set in the server configuration, so it cannot be changed here.");
            return ChangePasswordFailed(model);
        }

        AdminSubUserLogin? sub;
        try
        {
            sub = await subUsers.FindForLoginAsync(name, ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not read the sub user table during admin password change");
            ModelState.AddModelError(string.Empty, "The password could not be changed right now. Please try again.");
            return ChangePasswordFailed(model);
        }

        if (sub is null || !sub.IsActive || !AdminPasswordHasher.Verify(model.CurrentPassword, sub.PasswordHash))
        {
            ModelState.AddModelError(nameof(model.CurrentPassword), "The current password is incorrect.");
            return ChangePasswordFailed(model);
        }

        await subUsers.UpdatePasswordHashAsync(sub.Id, AdminPasswordHasher.Hash(model.NewPassword), ct);
        logger.LogInformation("Admin sub user {UserName} changed their password", name);

        TempData["AdminToast"] = "Your password has been changed.";
        return RedirectToAction(nameof(ChangePassword));
    }

    /// <summary>The rules listed on the Change Password page. Returns the first rule not met, or null.</summary>
    private static string? PasswordRuleError(string password)
    {
        if (!password.Any(char.IsUpper)) return "Include at least one uppercase letter (A–Z).";
        if (!password.Any(char.IsLower)) return "Include at least one lowercase letter (a–z).";
        if (!password.Any(char.IsDigit)) return "Include at least one number (0–9).";
        if (password.All(char.IsLetterOrDigit)) return "Include at least one special character (for example ! @ # $ % ^ & *).";
        return null;
    }

    private ViewResult ChangePasswordFailed(AdminChangePasswordForm model)
    {
        model.CurrentPassword = "";
        model.NewPassword = "";
        model.ConfirmPassword = "";
        return View(ChangePasswordView, model);
    }

    private static IEnumerable<Claim> PermissionClaims(bool reset, bool messages, bool email)
    {
        if (reset) yield return new Claim("perm", "reset");
        if (messages) yield return new Claim("perm", "messages");
        if (email) yield return new Claim("perm", "email");
    }
}
