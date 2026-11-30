using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using iTutor.AuthenticationService.CaptchaService;
using iTutor.AuthenticationService.Configuration;
using iTutor.AuthenticationService.Models;
using iTutor.AuthenticationService.Services;

namespace iTutor.AuthenticationService.Controllers;

/// <summary>Admin user lookup and password reset. Called only by the Web app, guarded by the X-Admin-Key header.</summary>
[ApiController]
[Route("api/auth/admin")]
public sealed class AdminUsersController(IAuthService auth, AdminUserManagementService manage, CaptchaValidator captcha, IOptions<AdminApiOptions> options, ILogger<AdminUsersController> logger) : ControllerBase
{
    [HttpPost("users/search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Search([FromBody] AdminUserSearchRequest request, CancellationToken cancellationToken)
    {
        if (!IsAuthorized())
            return Unauthorized();

        var users = await auth.SearchUsersAsync(request.Query, cancellationToken);
        return Ok(users);
    }

    /// <summary>Checks the admin sign-in CAPTCHA. The challenge is used up whether it passes or not.</summary>
    [HttpPost("captcha/verify")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult VerifyCaptcha([FromBody] AdminCaptchaVerifyRequest request)
    {
        if (!IsAuthorized())
            return Unauthorized();

        if (captcha.ValidateAndConsume(request.CaptchaId, request.CaptchaAnswer))
            return NoContent();

        return Problem(detail: "The security check is incorrect or expired. Please try again.", statusCode: StatusCodes.Status400BadRequest, title: "CAPTCHA verification failed");
    }

    [HttpPost("users/{id:int}/reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] AdminResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (!IsAuthorized())
            return Unauthorized();

        var outcome = await auth.AdminResetPasswordAsync(id, request.NewPassword, cancellationToken);
        logger.LogInformation("Admin password reset for user {UserId} finished with status {Status}", id, outcome.Status);

        return outcome.Status == AuthStatus.Ok
            ? NoContent()
            : Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Password not reset");
    }

    [HttpPost("manage/search")]
    public async Task<IActionResult> ManageSearch([FromBody] AdminManageSearchRequest request, CancellationToken cancellationToken)
    {
        if (!IsAuthorized())
            return Unauthorized();

        return Ok(await manage.SearchAsync(request.By, request.Query, cancellationToken));
    }

    [HttpPost("manage/{id:int}/active")]
    public async Task<IActionResult> ManageSetActive(int id, [FromBody] AdminSetActiveRequest request, CancellationToken cancellationToken)
    {
        if (!IsAuthorized())
            return Unauthorized();

        return OutcomeResult(await manage.SetActiveAsync(id, request.Active, cancellationToken));
    }

    [HttpDelete("manage/{id:int}")]
    public async Task<IActionResult> ManageDelete(int id, CancellationToken cancellationToken)
    {
        if (!IsAuthorized())
            return Unauthorized();

        return OutcomeResult(await manage.DeleteAsync(id, cancellationToken));
    }

    [HttpPost("manage/create")]
    public async Task<IActionResult> ManageCreate([FromBody] AdminCreateUserRequest request, CancellationToken cancellationToken)
    {
        if (!IsAuthorized())
            return Unauthorized();

        return OutcomeResult(await manage.CreateAsync(request.UserName, request.Email, request.MobileNumber, request.Password, cancellationToken));
    }

    private IActionResult OutcomeResult(AuthOutcome outcome) => outcome.Status switch
    {
        AuthStatus.Ok => NoContent(),
        AuthStatus.Conflict => Problem(detail: outcome.Message, statusCode: StatusCodes.Status409Conflict, title: "Not done"),
        AuthStatus.ValidationFailed => Problem(detail: outcome.Message, statusCode: StatusCodes.Status400BadRequest, title: "Not done"),
        _ => Problem(detail: outcome.Message, statusCode: StatusCodes.Status404NotFound, title: "Not done")
    };

    private bool IsAuthorized()
    {
        var expected = options.Value.Key;
        if (string.IsNullOrEmpty(expected))
            return false;

        var supplied = Request.Headers["X-Admin-Key"].ToString();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(expected));
    }
}

/// <summary>Body for the admin CAPTCHA check.</summary>
public sealed record AdminCaptchaVerifyRequest(string? CaptchaId, string? CaptchaAnswer);
