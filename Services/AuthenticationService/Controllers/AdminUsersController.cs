using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using iTutor.AuthenticationService.Configuration;
using iTutor.AuthenticationService.Models;
using iTutor.AuthenticationService.Services;

namespace iTutor.AuthenticationService.Controllers;

/// <summary>Admin user lookup and password reset. Called only by the Web app, guarded by the X-Admin-Key header.</summary>
[ApiController]
[Route("api/auth/admin")]
public sealed class AdminUsersController(IAuthService auth, IOptions<AdminApiOptions> options, ILogger<AdminUsersController> logger) : ControllerBase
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

    private bool IsAuthorized()
    {
        var expected = options.Value.Key;
        if (string.IsNullOrEmpty(expected))
            return false;

        var supplied = Request.Headers["X-Admin-Key"].ToString();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(expected));
    }
}
