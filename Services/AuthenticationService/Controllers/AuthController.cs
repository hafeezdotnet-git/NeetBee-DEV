using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using iTutor.AuthenticationService.Configuration;
using iTutor.AuthenticationService.CaptchaService;
using iTutor.AuthenticationService.Models;
using iTutor.AuthenticationService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace iTutor.AuthenticationService.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService auth, CaptchaValidator captcha, IOptions<AuthOptions> options, ILogger<AuthController> logger) : ControllerBase
{
    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    /// <summary>Tells the sign-up page whether a user name or email address is already registered. Public.</summary>
    [HttpPost("availability")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Availability([FromBody] AvailabilityRequest request, CancellationToken cancellationToken)
    {
        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var result = await auth.CheckAvailabilityAsync(request.UserName, request.Email, cancellationToken);
        return Ok(new { userNameTaken = result.UserNameTaken, emailTaken = result.EmailTaken });
    }

    /// <summary>Creates a user account.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/register for user {UserName} from {IpAddress}", request.UserName, ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var outcome = await auth.RegisterAsync(request, cancellationToken);
        logger.LogInformation("POST api/auth/register finished with status {Status}", outcome.Status);

        return outcome.Status switch
        {
            AuthStatus.Ok => StatusCode(StatusCodes.Status201Created, new { id = outcome.UserId }),
            AuthStatus.Conflict => Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict),
            _ => Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest)
        };
    }

    /// <summary>Validates credentials and returns an access token and a refresh token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/login from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        if (!captcha.ValidateAndConsume(request.CaptchaId, request.CaptchaAnswer))
            return Problem(detail: "The CAPTCHA is incorrect or expired. Please try again.", statusCode: StatusCodes.Status400BadRequest, title: "CAPTCHA verification failed");

        var outcome = await auth.LoginAsync(request, ClientIp, cancellationToken);
        logger.LogInformation("POST api/auth/login finished with status {Status}", outcome.Status);

        return outcome.Tokens is { } tokens
            ? Ok(tokens)
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status401Unauthorized, title: "Login failed");
    }

    /// <summary>Rotates a refresh token and returns a new access token and refresh token.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/refresh from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var outcome = await auth.RefreshAsync(request.RefreshToken, ClientIp, cancellationToken);
        logger.LogInformation("POST api/auth/refresh finished with status {Status}", outcome.Status);

        return outcome.Tokens is { } tokens
            ? Ok(tokens)
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status401Unauthorized, title: "Refresh failed");
    }

    /// <summary>
    /// Emails a 6-digit sign-in code. Returns 202 when the email is sent. The same code signs in or creates the account.
    /// </summary>
    [HttpPost("otp/request")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RequestEmailCode([FromBody] EmailCodeRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/otp/request from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        if (!captcha.ValidateAndConsume(request.CaptchaId, request.CaptchaAnswer))
            return Problem(detail: "The CAPTCHA is incorrect or expired. Please try again.", statusCode: StatusCodes.Status400BadRequest, title: "CAPTCHA verification failed");

        var outcome = await auth.RequestEmailCodeAsync(request.Email, cancellationToken);
        logger.LogInformation("POST api/auth/otp/request finished with status {Status}", outcome.Status);

        return outcome.Status switch
        {
            AuthStatus.Ok => outcome.DevCode is null ? Accepted() : Accepted(new { devCode = outcome.DevCode }),
            AuthStatus.RateLimited => Problem(detail: outcome.Message, statusCode: StatusCodes.Status429TooManyRequests, title: "Please wait"),
            _ => Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Code not sent")
        };
    }

    /// <summary>
    /// Checks an emailed 6-digit code and signs the user in, creating the account on first use.
    /// The code is never logged.
    /// </summary>
    [HttpPost("otp/verify")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VerifyEmailCode([FromBody] VerifyCodeRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/otp/verify from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var outcome = await auth.VerifyEmailCodeAsync(request.Email, request.Code, ClientIp, cancellationToken);
        logger.LogInformation("POST api/auth/otp/verify finished with status {Status}", outcome.Status);

        if (outcome.Tokens is { } tokens)
            return Ok(tokens);

        return outcome.Status == AuthStatus.Conflict
            ? Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict, title: "Sign-in failed")
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed");
    }

    /// <summary>
    /// Signs in with a Gmail account, creating the account on first use. This single endpoint serves both
    /// "Login with Gmail" and "Register with Gmail" on the web app. The auth service asks Google to verify the token.
    /// The Google access token is never logged.
    /// </summary>
    [HttpPost("google")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Google([FromBody] GoogleSignInRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/google from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var outcome = await auth.GoogleSignInAsync(request.AccessToken, ClientIp, cancellationToken);
        logger.LogInformation("POST api/auth/google finished with status {Status}", outcome.Status);

        if (outcome.Tokens is { } tokens)
            return Ok(tokens);

        return outcome.Status == AuthStatus.Conflict
            ? Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict, title: "Google sign-in failed")
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status401Unauthorized, title: "Google sign-in failed");
    }

    /// <summary>
    /// Emails a password-reset code. Needs a solved CAPTCHA, which stops automated requests. Always returns 202,
    /// so the response does not reveal whether the address has an account.
    /// </summary>
    [HttpPost("password/forgot")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/password/forgot from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        if (!captcha.ValidateAndConsume(request.CaptchaId, request.CaptchaAnswer))
            return Problem(detail: "The CAPTCHA is incorrect or expired. Please try again.", statusCode: StatusCodes.Status400BadRequest, title: "CAPTCHA verification failed");

        var outcome = await auth.RequestPasswordResetAsync(request.Email, cancellationToken);
        return outcome.DevCode is null ? Accepted() : Accepted(new { devCode = outcome.DevCode });
    }

    /// <summary>
    /// Checks an emailed password-reset code and sets the new password. Signs the account out everywhere.
    /// The code and the password are never logged.
    /// </summary>
    [HttpPost("password/reset")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/password/reset from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var outcome = await auth.ResetPasswordAsync(request.Email, request.Code, request.NewPassword, cancellationToken);
        logger.LogInformation("POST api/auth/password/reset finished with status {Status}", outcome.Status);

        return outcome.Status == AuthStatus.Ok
            ? NoContent()
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Password not changed");
    }

    /// <summary>
    /// Step 1 of sign-up: checks the details and emails a 6-digit code. No account is created until the code is confirmed.
    /// </summary>
    [HttpPost("register/request")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RequestRegistrationCode([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/register/request from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        if (!captcha.ValidateAndConsume(request.CaptchaId, request.CaptchaAnswer))
            return Problem(detail: "The CAPTCHA is incorrect or expired. Please try again.", statusCode: StatusCodes.Status400BadRequest, title: "CAPTCHA verification failed");

        var outcome = await auth.RequestRegistrationCodeAsync(request, cancellationToken);
        logger.LogInformation("POST api/auth/register/request finished with status {Status}", outcome.Status);

        return outcome.Status switch
        {
            AuthStatus.Ok => outcome.DevCode is null ? Accepted() : Accepted(new { devCode = outcome.DevCode }),
            AuthStatus.Conflict => Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict, title: "Account already exists"),
            AuthStatus.RateLimited => Problem(detail: outcome.Message, statusCode: StatusCodes.Status429TooManyRequests, title: "Please wait"),
            _ => Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Code not sent")
        };
    }

    /// <summary>
    /// Step 2 of sign-up: checks the emailed code, creates the account and signs the user in. The code is never logged.
    /// </summary>
    [HttpPost("register/verify")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VerifyRegistration([FromBody] VerifyCodeRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/register/verify from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        var outcome = await auth.VerifyRegistrationAsync(request.Email, request.Code, ClientIp, cancellationToken);
        logger.LogInformation("POST api/auth/register/verify finished with status {Status}", outcome.Status);

        if (outcome.Tokens is { } tokens)
            return Ok(tokens);

        return outcome.Status == AuthStatus.Conflict
            ? Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict, title: "Sign-up failed")
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status401Unauthorized, title: "Sign-up failed");
    }

    /// <summary>Revokes the refresh token's family. Always returns 204 for well-formed requests.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("POST api/auth/logout from {IpAddress}", ClientIp);

        if (!options.Value.IsTokenBased)
            return LegacyModeUnavailable();

        await auth.LogoutAsync(request.RefreshToken, ClientIp, cancellationToken);
        logger.LogInformation("POST api/auth/logout completed");
        return NoContent();
    }

    /// <summary>Returns the identity from a valid access token (protected endpoint).</summary>
    /// <summary>Signed-in user changes their own password (also used for the forced change after an admin reset).</summary>
    [HttpPost("password/change")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(id, out var userId))
            return Unauthorized();

        var outcome = await auth.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, cancellationToken);
        logger.LogInformation("POST api/auth/password/change for UserId {UserId} finished with status {Status}", userId, outcome.Status);

        return outcome.Status == AuthStatus.Ok && outcome.Tokens is not null
            ? Ok(outcome.Tokens)
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Password not changed");
    }

    /// <summary>Saves the signed-in user's details. Rejected when a field is invalid or the mobile number belongs to another account.</summary>
    [HttpPut("me/profile")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProfile([FromBody] ProfileRequest request, CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(id, out var userId))
            return Unauthorized();

        var outcome = await auth.UpdateProfileAsync(userId, request, cancellationToken);
        logger.LogInformation("PUT api/auth/me/profile for UserId {UserId} finished with status {Status}", userId, outcome.Status);

        return outcome.Status switch
        {
            AuthStatus.Ok => NoContent(),
            AuthStatus.Conflict => Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict, title: "Mobile number in use"),
            _ => Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Profile not saved")
        };
    }

    /// <summary>The signed-in user's own saved details. The user id comes from the token, never from the request.</summary>
    [HttpGet("me/profile")]
    [Authorize]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(id, out var userId))
            return Unauthorized();

        var profile = await auth.GetProfileAsync(userId, cancellationToken);
        logger.LogDebug("GET api/auth/me/profile for UserId {UserId}", userId);
        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Me()
    {
        var id = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var userName = User.FindFirstValue(JwtRegisteredClaimNames.UniqueName);
        logger.LogDebug("GET api/auth/me for UserId {UserId}", id);

        return Ok(new { id, userName });
    }

    private ObjectResult LegacyModeUnavailable()
    {
        logger.LogWarning("Request rejected: Auth_type is Existing, which has no implementation in this codebase");
        return Problem(
            detail: "Auth_type is 'Existing'. No legacy login implementation exists in this codebase.",
            statusCode: StatusCodes.Status501NotImplemented);
    }
}
