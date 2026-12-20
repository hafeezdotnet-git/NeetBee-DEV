using iTutor.AuthenticationService.Models;

namespace iTutor.AuthenticationService.Services;

public interface IAuthService
{
    Task<AuthOutcome> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<AvailabilityResult> CheckAvailabilityAsync(string? userName, string? email, CancellationToken cancellationToken);

    Task<AuthOutcome> ChangePasswordAsync(int userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
    Task<AuthOutcome> UpdateProfileAsync(int userId, ProfileRequest request, CancellationToken cancellationToken);

    /// <summary>The user's own saved details, or null when the account does not exist or is turned off.</summary>
    Task<ProfileResponse?> GetProfileAsync(int userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminUserSummary>> SearchUsersAsync(string query, CancellationToken cancellationToken);

    Task<AuthOutcome> AdminResetPasswordAsync(int userId, string newPassword, CancellationToken cancellationToken);

    Task<AuthOutcome> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken cancellationToken);

    Task<AuthOutcome> RefreshAsync(string refreshToken, string? ipAddress, CancellationToken cancellationToken);

    /// <summary>Signs in with a Gmail (Google) account, or creates one on first use. Used by "Login with Gmail" and "Register with Gmail".</summary>
    Task<AuthOutcome> GoogleSignInAsync(string accessToken, string? ipAddress, CancellationToken cancellationToken);

    /// <summary>Emails a 6-digit sign-in code. Used by "Sign in with an email code" and "Sign up with an email code".</summary>
    Task<AuthOutcome> RequestEmailCodeAsync(string email, CancellationToken cancellationToken);

    /// <summary>Checks an emailed code and signs the user in, creating the account on first use.</summary>
    Task<AuthOutcome> VerifyEmailCodeAsync(string email, string code, string? ipAddress, CancellationToken cancellationToken);

    /// <summary>Emails a password-reset code if the address belongs to an active account. Always reports success.</summary>
    Task<AuthOutcome> RequestPasswordResetAsync(string emailAddress, CancellationToken cancellationToken);

    /// <summary>Checks a password-reset code, sets the new password and signs the user out everywhere.</summary>
    Task<AuthOutcome> ResetPasswordAsync(string emailAddress, string code, string newPassword, CancellationToken cancellationToken);

    /// <summary>Step 1 of sign-up: checks the details, keeps them until the email code is confirmed, and emails the code.</summary>
    Task<AuthOutcome> RequestRegistrationCodeAsync(RegisterRequest request, CancellationToken cancellationToken);

    /// <summary>Step 2 of sign-up: checks the emailed code, creates the account and signs the user in.</summary>
    Task<AuthOutcome> VerifyRegistrationAsync(string emailAddress, string code, string? ipAddress, CancellationToken cancellationToken);

    Task LogoutAsync(string refreshToken, string? ipAddress, CancellationToken cancellationToken);
}
