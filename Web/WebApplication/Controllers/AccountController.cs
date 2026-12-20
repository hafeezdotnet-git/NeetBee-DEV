using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

public sealed class AccountController(IIdentityClient gateway, IConfiguration configuration, ILogger<AccountController> logger, QuestionCache questionCache) : Controller
{
    /// <summary>Name of the temporary cookie that holds the Google sign-in result.</summary>
    public const string ExternalScheme = "External";

    /// <summary>True when a Google client ID and secret are configured.</summary>
    private bool GoogleEnabled =>
        !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientId"])
        && !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientSecret"]);

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Login(string? returnUrl = null, CancellationToken ct = default)
    {
        logger.LogInformation("GET Account/Login requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Login page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        var model = new LoginViewModel { ReturnUrl = returnUrl };
        await RefreshCaptchaAsync(model, ct);
        return View(model);
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/Login for user {Username}", model.Username);

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Login form is invalid for user {Username}", model.Username);
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        var signIn = await gateway.LoginAsync(model.Username.Trim(), model.Password, model.CaptchaId, model.CaptchaAnswer, ct);
        if (!signIn.Ok || signIn.Value is null)
        {
            logger.LogWarning("Login failed at gateway for user {Username}: {Error}", model.Username, signIn.Error);
            ModelState.AddModelError(string.Empty, signIn.Error ?? "Sign-in failed. Please try again.");
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        var me = await gateway.MeAsync(signIn.Value.AccessToken, ct);
        if (!me.Ok || me.Value is null)
        {
            logger.LogWarning("Login for user {Username} succeeded but the identity lookup failed: {Error}", model.Username, me.Error);
            ModelState.AddModelError(string.Empty, me.Error ?? "Sign-in failed. Please try again.");
            return View(model);
        }

        await SignInAsync(me.Value, signIn.Value);
        logger.LogInformation("Login completed for user {UserName}", me.Value.UserName);

        if (signIn.Value.MustChangePassword)
            return RedirectToAction(nameof(ForceChangePassword));

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectAfterSignIn();
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register()
    {
        logger.LogInformation("GET Account/Register requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Register page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        return View(new RegisterViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/Register for user {UserName}", model.UserName);

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Register form is invalid for user {UserName}", model.UserName);
            return View(model);
        }

        var result = await gateway.RegisterAsync(
            model.UserName.Trim(), model.Email.Trim(), model.Password, ct);

        if (!result.Ok)
        {
            logger.LogWarning("Register failed at gateway for user {UserName}: {Error}", model.UserName, result.Error);
            ModelState.AddModelError(string.Empty, result.Error ?? "Account could not be created.");
            return View(model);
        }

        logger.LogInformation("Account created for user {UserName}", model.UserName);
        TempData["Message"] = "Your account has been created. Please sign in.";
        return RedirectToAction(nameof(Login));
    }

    /// <summary>Step 1 of email-code sign-in: asks for an email address.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> EmailCode(CancellationToken ct)
    {
        logger.LogInformation("GET Account/EmailCode requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Email code page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        var model = new EmailCodeViewModel();
        await RefreshCaptchaAsync(model, ct);
        return View(model);
    }

    /// <summary>Step 1 (submit): emails a 6-digit code, then moves on to the code entry page.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EmailCode(EmailCodeViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/EmailCode for {Email}", MaskEmail(model.Email));

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Email code form is invalid for {Email}", MaskEmail(model.Email));
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        var email = model.Email.Trim();
        var sent = await gateway.RequestEmailCodeAsync(email, model.CaptchaId, model.CaptchaAnswer, ct);
        if (!sent.Ok)
        {
            logger.LogWarning("Email code request failed at gateway for {Email}: {Error}", MaskEmail(email), sent.Error);
            ModelState.AddModelError(string.Empty, sent.Error ?? "The code could not be sent. Please try again.");
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        // Kept in TempData rather than the URL, so the address is not shown in the address bar.
        TempData["OtpEmail"] = email;
        logger.LogInformation("Email code sent for {Email}, redirecting to code entry", MaskEmail(email));
        return RedirectToAction(nameof(VerifyCode));
    }

    /// <summary>Step 2 of email-code sign-in: asks for the 6-digit code that was emailed.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult VerifyCode()
    {
        logger.LogInformation("GET Account/VerifyCode requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Verify code page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        if (TempData["OtpEmail"] is not string email || string.IsNullOrEmpty(email))
        {
            logger.LogWarning("Verify code page has no pending email; redirecting to EmailCode");
            return RedirectToAction(nameof(EmailCode));
        }

        TempData.Keep("OtpEmail");
        return View(new VerifyCodeViewModel { Email = email });
    }

    /// <summary>
    /// Step 2 (submit): checks the code and signs the user in. The account is created on the first successful sign-in.
    /// The code is never logged.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyCode(VerifyCodeViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/VerifyCode for {Email}", MaskEmail(model.Email));

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Verify code form is invalid for {Email}", MaskEmail(model.Email));
            return View(model);
        }

        var signIn = await gateway.VerifyEmailCodeAsync(model.Email.Trim(), model.Code.Trim(), ct);
        if (!signIn.Ok || signIn.Value is null)
        {
            logger.LogWarning("Email code verification failed at gateway for {Email}: {Error}", MaskEmail(model.Email), signIn.Error);
            ModelState.AddModelError(string.Empty, signIn.Error ?? "The code is incorrect or has expired.");
            return View(model);
        }

        var me = await gateway.MeAsync(signIn.Value.AccessToken, ct);
        if (!me.Ok || me.Value is null)
        {
            logger.LogWarning("Email code sign-in for {Email} succeeded but the identity lookup failed: {Error}", MaskEmail(model.Email), me.Error);
            ModelState.AddModelError(string.Empty, me.Error ?? "Sign-in failed. Please try again.");
            return View(model);
        }

        await SignInAsync(me.Value, signIn.Value);
        TempData.Remove("OtpEmail");
        logger.LogInformation("Email code sign-in completed for user {UserName}", me.Value.UserName);
        return RedirectAfterSignIn();
    }

    /// <summary>
    /// Starts "Login with Gmail" or "Register with Gmail". Sends the user to Google to approve access.
    /// Both buttons use this action, because a Gmail sign-in creates the account on first use.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult GoogleLogin(string? returnUrl = null)
    {
        logger.LogInformation("GET Account/GoogleLogin requested");

        if (!GoogleEnabled)
        {
            logger.LogWarning("Gmail sign-in requested but Authentication:Google:ClientId or ClientSecret is not configured");
            TempData["Error"] = "Gmail sign-in is not set up yet. Please use your username and password.";
            return RedirectToAction(nameof(Login));
        }

        var callbackUrl = Url.Action(nameof(GoogleResponse), new { returnUrl });
        logger.LogDebug("Redirecting to Google sign-in with callback {CallbackUrl}", callbackUrl);
        return Challenge(new AuthenticationProperties { RedirectUri = callbackUrl }, GoogleDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Google sends the user back here after they approve or cancel the Gmail sign-in.
    /// The Google access token goes to the auth service, which asks Google who it belongs to and signs the user in.
    /// The access token is never logged.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GoogleResponse(string? returnUrl, CancellationToken ct)
    {
        logger.LogInformation("GET Account/GoogleResponse received from Google");

        var external = await HttpContext.AuthenticateAsync(ExternalScheme);
        await HttpContext.SignOutAsync(ExternalScheme); // the temporary cookie is no longer needed

        var accessToken = external.Succeeded ? external.Properties?.GetTokenValue("access_token") : null;
        if (string.IsNullOrEmpty(accessToken))
        {
            logger.LogWarning("Gmail sign-in returned no access token (cancelled or failed at Google): {Failure}", external.Failure?.Message);
            TempData["Error"] = "Gmail sign-in was cancelled or could not be completed.";
            return RedirectToAction(nameof(Login));
        }

        var signIn = await gateway.GoogleSignInAsync(accessToken, ct);
        if (!signIn.Ok || signIn.Value is null)
        {
            logger.LogWarning("Gmail sign-in failed at gateway: {Error}", signIn.Error);
            TempData["Error"] = signIn.Error ?? "Gmail sign-in failed. Please try again.";
            return RedirectToAction(nameof(Login));
        }

        var me = await gateway.MeAsync(signIn.Value.AccessToken, ct);
        if (!me.Ok || me.Value is null)
        {
            logger.LogWarning("Gmail sign-in succeeded but the identity lookup failed: {Error}", me.Error);
            TempData["Error"] = me.Error ?? "Gmail sign-in failed. Please try again.";
            return RedirectToAction(nameof(Login));
        }

        await SignInAsync(me.Value, signIn.Value);
        logger.LogInformation("Gmail sign-in completed for user {UserName}", me.Value.UserName);

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectAfterSignIn();
    }

    /// <summary>Where Program.cs sends the user when Google reports a cancelled or failed sign-in.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult GoogleFailed()
    {
        TempData["Error"] = "Google sign-in was cancelled or could not be completed. Please try again.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        logger.LogInformation("POST Account/Logout for user {UserName}", User.Identity?.Name);

        var refreshToken = await HttpContext.GetTokenAsync("refresh_token");
        if (!string.IsNullOrEmpty(refreshToken))
        {
            await gateway.LogoutAsync(refreshToken, ct);
            logger.LogDebug("Refresh token revoked at gateway during logout");
        }
        else
        {
            logger.LogWarning("Logout for user {UserName} had no refresh token to revoke", User.Identity?.Name);
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        logger.LogInformation("Logout completed for user {UserName}", User.Identity?.Name);
        return RedirectToAction(nameof(LoggedOut));
    }

    /// <summary>Tells the sign-up page whether a user name or email address is already registered.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckAvailability(string? userName, string? email, CancellationToken ct)
    {
        var result = await gateway.CheckAvailabilityAsync(userName ?? string.Empty, email ?? string.Empty, ct);
        if (!result.Ok || result.Value is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = result.Error ?? "Could not check right now." });
        return Json(new { userNameTaken = result.Value.UserNameTaken, emailTaken = result.Value.EmailTaken });
    }


    /// <summary>Gives the page a new security check. The refresh button on the sign-in pages calls this.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> NewCaptcha(CancellationToken ct)
    {
        var captcha = await NewCaptchaAsync(ct);
        if (captcha is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "The security check could not be loaded. Please try again." });
        }

        return Json(new { id = captcha.Value.Id, image = captcha.Value.Image });
    }

    private async Task<(string Id, string Image)?> NewCaptchaAsync(CancellationToken ct)
    {
        // A failed call to the sign-in service is retried, so the page does not show without a security check.
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var captcha = await gateway.GetCaptchaAsync(ct);
            if (captcha.Ok && captcha.Value is not null)
                return (captcha.Value.Id, captcha.Value.ImageData);

            logger.LogWarning("Security check could not be loaded (attempt {Attempt} of 3): {Error}", attempt, captcha.Error);
            if (attempt < 3) await Task.Delay(300, ct);
        }

        return null;
    }

    private async Task RefreshCaptchaAsync(LoginViewModel model, CancellationToken ct)
    {
        var captcha = await NewCaptchaAsync(ct);
        // Posted values win over model values in the form, so drop them. Otherwise the hidden CaptchaId
        // stays on the old, already used challenge and the new image can never be accepted.
        ModelState.Remove(nameof(model.CaptchaId));
        ModelState.Remove(nameof(model.CaptchaAnswer));
        model.CaptchaId = captcha?.Id ?? string.Empty;
        model.CaptchaImage = captcha?.Image ?? string.Empty;
        model.CaptchaAnswer = string.Empty;
    }

    private async Task RefreshCaptchaAsync(EmailCodeViewModel model, CancellationToken ct)
    {
        var captcha = await NewCaptchaAsync(ct);
        // Posted values win over model values in the form, so drop them. Otherwise the hidden CaptchaId
        // stays on the old, already used challenge and the new image can never be accepted.
        ModelState.Remove(nameof(model.CaptchaId));
        ModelState.Remove(nameof(model.CaptchaAnswer));
        model.CaptchaId = captcha?.Id ?? string.Empty;
        model.CaptchaImage = captcha?.Image ?? string.Empty;
        model.CaptchaAnswer = string.Empty;
    }

    /// <summary>Step 1 of a password reset: shows the email and security-check form.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword(CancellationToken ct)
    {
        logger.LogInformation("GET Account/ForgotPassword requested");

        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Dashboard");

        var model = new ForgotPasswordViewModel();
        await RefreshCaptchaAsync(model, ct);
        return View(model);
    }

    /// <summary>Step 1 (submit): emails a 6-digit reset code, then moves on to the reset page.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        var email = model.Email.Trim();
        var sent = await gateway.RequestPasswordResetAsync(email, model.CaptchaId, model.CaptchaAnswer, ct);
        if (!sent.Ok)
        {
            logger.LogWarning("Password reset request failed at gateway for {Email}: {Error}", MaskEmail(email), sent.Error);
            ModelState.AddModelError(string.Empty, sent.Error ?? "The reset code could not be sent. Please try again.");
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        // Kept in TempData rather than the URL, so the address is not shown in the address bar.
        TempData["ResetEmail"] = email;
        if (!string.IsNullOrEmpty(sent.Value))
            TempData["DevOtp"] = sent.Value; // only returned when SHOW_OTP_IN_UI is YES or Y

        logger.LogInformation("Password reset code sent for {Email}, redirecting to reset page", MaskEmail(email));
        return RedirectToAction(nameof(ResetPassword));
    }

    /// <summary>Step 2 of a password reset: asks for the emailed code and the new password.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetPassword()
    {
        logger.LogInformation("GET Account/ResetPassword requested");

        if (TempData.Peek("ResetEmail") is not string email || string.IsNullOrEmpty(email))
            return RedirectToAction(nameof(ForgotPassword));

        // Peek does not consume the values, so a refresh or a validation error keeps them.
        TempData.Keep("ResetEmail");
        TempData.Keep("DevOtp");
        return View(new ResetPasswordViewModel { Email = email });
    }

    /// <summary>Step 2 (submit): checks the code and sets the new password.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        if (model.NewPassword != model.ConfirmPassword)
        {
            ModelState.AddModelError(nameof(model.ConfirmPassword), "The passwords do not match.");
            return View(model);
        }

        var email = model.Email.Trim();
        var reset = await gateway.ResetPasswordAsync(email, model.Code.Trim(), model.NewPassword, ct);
        if (!reset.Ok)
        {
            logger.LogWarning("Password reset failed at gateway for {Email}: {Error}", MaskEmail(email), reset.Error);
            ModelState.AddModelError(string.Empty, reset.Error ?? "The code is incorrect or has expired.");
            TempData.Keep("ResetEmail");
            TempData.Keep("DevOtp");
            return View(model);
        }

        TempData.Remove("ResetEmail");
        TempData.Remove("DevOtp");
        TempData["Toast"] = "Your password has been reset. Please sign in with your new password.";
        logger.LogInformation("Password reset completed for {Email}", MaskEmail(email));
        return RedirectToAction(nameof(Login));
    }

    private async Task RefreshCaptchaAsync(ForgotPasswordViewModel model, CancellationToken ct)
    {
        var captcha = await NewCaptchaAsync(ct);
        // Posted values win over model values in the form, so drop them (see the login version above).
        ModelState.Remove(nameof(model.CaptchaId));
        ModelState.Remove(nameof(model.CaptchaAnswer));
        model.CaptchaId = captcha?.Id ?? string.Empty;
        model.CaptchaImage = captcha?.Image ?? string.Empty;
        model.CaptchaAnswer = string.Empty;
    }

    /// <summary>The page shown after the user signs out.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult LoggedOut()
    {
        ViewData["Title"] = "Logged out";
        return View();
    }

    /// <summary>
    /// Writes the signed-in user's identity and tokens into the "neetbee.session" cookie.
    /// The access token and refresh token are stored in the cookie, not logged.
    /// </summary>
    /// <summary>Change Password for a signed-in member, from the profile menu.</summary>
    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword()
    {
        logger.LogInformation("GET Account/ChangePassword requested");
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        var accessToken = await HttpContext.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(accessToken))
        {
            ModelState.AddModelError(string.Empty, "Your session has expired. Please sign in again.");
            return View(model);
        }

        var changed = await gateway.ChangePasswordAsync(accessToken, model.CurrentPassword, model.NewPassword, ct);
        if (!changed.Ok || changed.Value is null)
        {
            ModelState.AddModelError(string.Empty, changed.Error ?? "Password not changed. Please try again.");
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? string.Empty;
        await SignInAsync(new CurrentUser(userId, userName), changed.Value);
        logger.LogInformation("Password changed by user {UserName}", userName);

        TempData["Toast"] = "Your password has been changed.";
        return RedirectToAction("Index", "Dashboard");
    }

    /// <summary>Asks a signed-in user to complete the details the app needs before using it.</summary>
    [HttpGet]
    [Authorize]
    public IActionResult CompleteProfile()
    {
        ViewData["Title"] = "Update your profile";
        return View(new CompleteProfileViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteProfile(CompleteProfileViewModel model, CancellationToken ct)
    {
        ViewData["Title"] = "Update your profile";
        var accessToken = await HttpContext.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(accessToken))
        {
            ViewData["Error"] = "Your session has expired. Please sign in again.";
            return View(model);
        }

        var input = new ProfileInput(
            model.MobileNumber, model.FirstName, model.LastName, model.Gender,
            model.Address, model.City, model.State, model.Pin);
        var saved = await gateway.UpdateProfileAsync(accessToken, input, ct);
        if (!saved.Ok)
        {
            ViewData["Error"] = saved.Error ?? "Your details were not saved. Please try again.";
            return View(model);
        }

        // Refresh the session so the profile requirement is removed from the cookie.
        var refreshToken = await HttpContext.GetTokenAsync("refresh_token");
        var refreshed = string.IsNullOrEmpty(refreshToken) ? null : await gateway.RefreshAsync(refreshToken, ct);
        if (refreshed is null || !refreshed.Ok || refreshed.Value is null)
        {
            TempData["Toast"] = "Your details were saved. Please sign in again.";
            return RedirectToAction(nameof(Login));
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? string.Empty;
        await SignInAsync(new CurrentUser(userId, userName), refreshed.Value);
        logger.LogInformation("Profile completed by user {UserName}", userName);

        TempData["Toast"] = "Your details have been saved.";
        return RedirectAfterSignIn();
    }

    /// <summary>Shown after an admin reset. The user picks a new password before using the app.</summary>
    [HttpGet]
    [Authorize]
    public IActionResult ForceChangePassword()
    {
        logger.LogInformation("GET Account/ForceChangePassword requested");
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForceChangePassword(ChangePasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        var accessToken = await HttpContext.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(accessToken))
        {
            ModelState.AddModelError(string.Empty, "Your session has expired. Please sign in again.");
            return View(model);
        }

        var changed = await gateway.ChangePasswordAsync(accessToken, model.CurrentPassword, model.NewPassword, ct);
        if (!changed.Ok || changed.Value is null)
        {
            ModelState.AddModelError(string.Empty, changed.Error ?? "Password not changed. Please try again.");
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? string.Empty;
        await SignInAsync(new CurrentUser(userId, userName), changed.Value);
        logger.LogInformation("Forced password change completed for user {UserName}", userName);

        TempData["Toast"] = "Your password has been changed.";
        return RedirectAfterSignIn();
    }

    private async Task SignInAsync(CurrentUser user, TokenResponse tokens)
    {
        logger.LogDebug("Writing session cookie for UserId {UserId}", user.Id);
        questionCache.WarmInBackground(tokens.AccessToken);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.UserName)
        };
        if (tokens.MustChangePassword)
            claims.Add(new Claim(iTutor.Web.Filters.ForcePasswordChangeFilter.ClaimType, "true"));
        if (tokens.ProfileRequired)
            claims.Add(new Claim(iTutor.Web.Filters.ForceProfileFilter.ClaimType, "true"));

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme,
            ClaimTypes.Name,
            ClaimTypes.Role);

        var properties = new AuthenticationProperties
        {
            IsPersistent = true,
            IssuedUtc = DateTimeOffset.UtcNow
        };
        properties.StoreTokens(SessionTokens.From(tokens, DateTimeOffset.UtcNow));

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            properties);

        logger.LogDebug("Session cookie written for UserId {UserId}", user.Id);
    }

    /// <summary>
    /// Shortens an email for logs, e.g. "ashfaq@gmail.com" becomes "a***@gmail.com".
    /// </summary>
    private static string MaskEmail(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "(empty)";

        var at = value.IndexOf('@');
        if (at <= 0)
            return value[..1] + "***";

        return value[..1] + "***" + value[at..];
    }

    /// <summary>
    /// Where a member goes straight after signing in: the Dashboard, which sends members without a paid plan
    /// on to the Welcome page (Admin > Plan Links). The flag is only a hint; the plan is checked on the server.
    /// </summary>
    private RedirectToActionResult RedirectAfterSignIn() => RedirectToAction("Index", "Dashboard", new { signedIn = 1 });
}
