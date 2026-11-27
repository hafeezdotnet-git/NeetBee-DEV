using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

public sealed class AccountController(GatewayClient gateway, IConfiguration configuration, ILogger<AccountController> logger) : Controller
{
    /// <summary>Developer testing only: SHOW_OTP_IN_UI set to YES or Y puts the emailed code into the code field.</summary>
    private bool ShowOtpInUi => configuration["SHOW_OTP_IN_UI"]?.Trim().ToUpperInvariant() is "YES" or "Y";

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

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectToAction("Index", "Dashboard");
    }

    private async Task RefreshCaptchaAsync(LoginViewModel model, CancellationToken ct)
    {
        var result = await gateway.GetCaptchaAsync(ct);
        if (result.Ok && result.Value is not null)
        {
            model.CaptchaId = result.Value.Id;
            model.CaptchaImage = result.Value.ImageData;
            model.CaptchaAnswer = string.Empty;
            // Tag Helpers prefer attempted ModelState values over the updated model values.
            // Remove the consumed challenge values so the refreshed image and hidden ID stay paired.
            ModelState.Remove(nameof(LoginViewModel.CaptchaId));
            ModelState.Remove(nameof(LoginViewModel.CaptchaAnswer));
        }
        else
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "CAPTCHA could not be loaded. Refresh the page to try again.");
        }
    }

    private async Task RefreshRegisterCaptchaAsync(RegisterViewModel model, CancellationToken ct)
    {
        var result = await gateway.GetCaptchaAsync(ct);
        if (result.Ok && result.Value is not null)
        {
            model.CaptchaId = result.Value.Id;
            model.CaptchaImage = result.Value.ImageData;
            model.CaptchaAnswer = string.Empty;
            ModelState.Remove(nameof(RegisterViewModel.CaptchaId));
        }
        else
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "The security check could not be loaded. Refresh the page to try again.");
        }
    }

    private async Task RefreshEmailCodeCaptchaAsync(EmailCodeViewModel model, CancellationToken ct)
    {
        var result = await gateway.GetCaptchaAsync(ct);
        if (result.Ok && result.Value is not null)
        {
            model.CaptchaId = result.Value.Id;
            model.CaptchaImage = result.Value.ImageData;
            model.CaptchaAnswer = string.Empty;
            ModelState.Remove(nameof(EmailCodeViewModel.CaptchaId));
        }
        else
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "The security check could not be loaded. Refresh the page to try again.");
        }
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> NewCaptcha(CancellationToken ct)
    {
        var result = await gateway.GetCaptchaAsync(ct);
        if (!result.Ok || result.Value is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = result.Error ?? "CAPTCHA could not be loaded. Please try again." });

        return Json(new { id = result.Value.Id, image = result.Value.ImageData });
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Register(CancellationToken ct)
    {
        logger.LogInformation("GET Account/Register requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Register page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        var model = new RegisterViewModel();
        await RefreshRegisterCaptchaAsync(model, ct);
        return View(model);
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
            await RefreshRegisterCaptchaAsync(model, ct);
            return View(model);
        }

        var sent = await gateway.RequestRegistrationCodeAsync(model.UserName.Trim(), model.Email.Trim(), model.Password, model.CaptchaId, model.CaptchaAnswer.Trim(), ct);
        if (!sent.Ok)
        {
            logger.LogWarning("Sign-up code request failed at gateway for user {UserName}: {Error}", model.UserName, sent.Error);
            ModelState.AddModelError(string.Empty, sent.Error ?? "The code could not be sent. Please try again.");
            model.Password = string.Empty;
            model.ConfirmPassword = string.Empty;
            ModelState.Remove(nameof(RegisterViewModel.Password));
            ModelState.Remove(nameof(RegisterViewModel.ConfirmPassword));
            await RefreshRegisterCaptchaAsync(model, ct);
            return View(model);
        }

        // The account is created only after the emailed code is confirmed. The address is kept in TempData, not the URL.
        TempData["RegisterEmail"] = model.Email.Trim();
        if (sent.Value is not null && ShowOtpInUi)
            TempData["DevOtp"] = sent.Value;
        logger.LogInformation("Sign-up code sent for user {UserName}, redirecting to code entry", model.UserName);
        return RedirectToAction(nameof(VerifyRegistration));
    }

    /// <summary>Step 2 of sign-up: asks for the 6-digit code emailed to the new address.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult VerifyRegistration()
    {
        logger.LogInformation("GET Account/VerifyRegistration requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Verify registration page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        if (TempData["RegisterEmail"] is not string email || string.IsNullOrEmpty(email))
        {
            logger.LogWarning("Verify registration page has no pending sign-up; redirecting to Register");
            return RedirectToAction(nameof(Register));
        }

        TempData.Keep("RegisterEmail");
        return View(new VerifyCodeViewModel { Email = email });
    }

    /// <summary>
    /// Step 2 (submit): checks the code, creates the account and signs the user in. The code is never logged.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyRegistration(VerifyCodeViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/VerifyRegistration for {Email}", MaskEmail(model.Email));
        TempData.Keep("RegisterEmail");

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Verify registration form is invalid for {Email}", MaskEmail(model.Email));
            return View(model);
        }

        var signIn = await gateway.VerifyRegistrationAsync(model.Email.Trim(), model.Code.Trim(), ct);
        if (!signIn.Ok || signIn.Value is null)
        {
            logger.LogWarning("Sign-up verification failed at gateway for {Email}: {Error}", MaskEmail(model.Email), signIn.Error);
            ModelState.AddModelError(string.Empty, signIn.Error ?? "The code is incorrect or has expired.");
            return View(model);
        }

        var me = await gateway.MeAsync(signIn.Value.AccessToken, ct);
        if (!me.Ok || me.Value is null)
        {
            logger.LogWarning("Sign-up for {Email} succeeded but the identity lookup failed: {Error}", MaskEmail(model.Email), me.Error);
            ModelState.AddModelError(string.Empty, me.Error ?? "Sign-in failed. Please try again.");
            return View(model);
        }

        await SignInAsync(me.Value, signIn.Value);
        TempData.Remove("RegisterEmail");
        TempData.Remove("DevOtp");
        logger.LogInformation("Account created and signed in for user {UserName}", me.Value.UserName);
        return RedirectToAction("Index", "Dashboard");
    }

    /// <summary>Shown after a successful registration, with a button that goes to the sign-in page.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Registered()
    {
        logger.LogInformation("GET Account/Registered requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Registered page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        // Only reachable straight after a registration; opening it directly goes to the sign-in page.
        if (TempData["RegisteredUserName"] is not string userName || string.IsNullOrEmpty(userName))
        {
            logger.LogDebug("Registered page has no pending registration; redirecting to Login");
            return RedirectToAction(nameof(Login));
        }

        ViewData["UserName"] = userName;
        return View();
    }

    /// <summary>Step 1 of a password reset: asks for the account's email address and the security check.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword(CancellationToken ct)
    {
        logger.LogInformation("GET Account/ForgotPassword requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Forgot password page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        var model = new ForgotPasswordViewModel();
        await RefreshCaptchaAsync(model, ct);
        return View(model);
    }

    /// <summary>
    /// Step 1 (submit): asks the auth service to email a reset code, then moves on to the code entry page.
    /// The same message is shown whether or not the address has an account.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/ForgotPassword for {Email}", MaskEmail(model.Email));

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Forgot password form is invalid for {Email}", MaskEmail(model.Email));
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        var email = model.Email.Trim();
        var sent = await gateway.RequestPasswordResetAsync(email, model.CaptchaId, model.CaptchaAnswer.Trim(), ct);
        if (!sent.Ok)
        {
            logger.LogWarning("Password reset request failed at gateway for {Email}: {Error}", MaskEmail(email), sent.Error);
            ModelState.AddModelError(string.Empty, sent.Error ?? "The code could not be sent. Please try again.");
            await RefreshCaptchaAsync(model, ct);
            return View(model);
        }

        // Kept in TempData rather than the URL, so the address is not shown in the address bar.
        if (sent.Value is not null && ShowOtpInUi) TempData["DevOtp"] = sent.Value;
        TempData["ResetEmail"] = email;
        TempData["Message"] = "If an account exists for that email, we have sent a 6-digit code. It expires in 10 minutes.";
        logger.LogInformation("Password reset code requested for {Email}, redirecting to code entry", MaskEmail(email));
        return RedirectToAction(nameof(ResetPassword));
    }

    /// <summary>Step 2 of a password reset: asks for the emailed code and the new password.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetPassword()
    {
        logger.LogInformation("GET Account/ResetPassword requested");

        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogDebug("Reset password page skipped: user is already signed in");
            return RedirectToAction("Index", "Dashboard");
        }

        if (TempData["ResetEmail"] is not string email || string.IsNullOrEmpty(email))
        {
            logger.LogWarning("Reset password page has no pending email; redirecting to ForgotPassword");
            return RedirectToAction(nameof(ForgotPassword));
        }

        TempData.Keep("ResetEmail");
        return View(new ResetPasswordViewModel { Email = email });
    }

    /// <summary>
    /// Step 2 (submit): checks the emailed code and sets the new password. The auth service signs out every session
    /// that used the old password. The code and the password are never logged.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken ct)
    {
        logger.LogInformation("POST Account/ResetPassword for {Email}", MaskEmail(model.Email));

        if (!ModelState.IsValid)
        {
            logger.LogWarning("Reset password form is invalid for {Email}", MaskEmail(model.Email));
            return View(model);
        }

        var result = await gateway.ResetPasswordAsync(model.Email.Trim(), model.Code.Trim(), model.NewPassword, ct);
        if (!result.Ok)
        {
            logger.LogWarning("Password reset failed at gateway for {Email}: {Error}", MaskEmail(model.Email), result.Error);
            ModelState.AddModelError(string.Empty, result.Error ?? "The password could not be changed. Please try again.");
            // Clear the typed values, and stop Tag Helpers from writing them back into the form.
            model.Code = string.Empty;
            model.NewPassword = string.Empty;
            model.ConfirmPassword = string.Empty;
            ModelState.Remove(nameof(ResetPasswordViewModel.Code));
            ModelState.Remove(nameof(ResetPasswordViewModel.NewPassword));
            ModelState.Remove(nameof(ResetPasswordViewModel.ConfirmPassword));
            return View(model);
        }

        TempData.Remove("ResetEmail");
        TempData.Remove("DevOtp");
        TempData["Message"] = "Your password has been changed. Please sign in with your new password.";
        logger.LogInformation("Password reset completed for {Email}", MaskEmail(model.Email));
        return RedirectToAction(nameof(Login));
    }

    /// <summary>Puts a fresh security check on the forgot password form. Each challenge works once.</summary>
    private async Task RefreshCaptchaAsync(ForgotPasswordViewModel model, CancellationToken ct)
    {
        var result = await gateway.GetCaptchaAsync(ct);
        if (result.Ok && result.Value is not null)
        {
            model.CaptchaId = result.Value.Id;
            model.CaptchaImage = result.Value.ImageData;
            model.CaptchaAnswer = string.Empty;
            ModelState.Remove(nameof(ForgotPasswordViewModel.CaptchaId));
            ModelState.Remove(nameof(ForgotPasswordViewModel.CaptchaAnswer));
        }
        else
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "CAPTCHA could not be loaded. Refresh the page to try again.");
        }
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
        await RefreshEmailCodeCaptchaAsync(model, ct);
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
            await RefreshEmailCodeCaptchaAsync(model, ct);
            return View(model);
        }

        var email = model.Email.Trim();
        var sent = await gateway.RequestEmailCodeAsync(email, model.CaptchaId, model.CaptchaAnswer.Trim(), ct);
        if (!sent.Ok)
        {
            logger.LogWarning("Email code request failed at gateway for {Email}: {Error}", MaskEmail(email), sent.Error);
            ModelState.AddModelError(string.Empty, sent.Error ?? "The code could not be sent. Please try again.");
            await RefreshEmailCodeCaptchaAsync(model, ct);
            return View(model);
        }

        // Kept in TempData rather than the URL, so the address is not shown in the address bar.
        if (sent.Value is not null && ShowOtpInUi) TempData["DevOtp"] = sent.Value;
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
        TempData.Remove("DevOtp");
        logger.LogInformation("Email code sign-in completed for user {UserName}", me.Value.UserName);
        return RedirectToAction("Index", "Dashboard");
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

        return RedirectToAction("Index", "Dashboard");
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
        return RedirectToAction(nameof(Login));
    }

    /// <summary>
    /// Writes the signed-in user's identity and tokens into the "neetbee.session" cookie.
    /// The access token and refresh token are stored in the cookie, not logged.
    /// </summary>
    private async Task SignInAsync(CurrentUser user, TokenResponse tokens)
    {
        logger.LogDebug("Writing session cookie for UserId {UserId}", user.Id);

        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName)
            },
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
}
