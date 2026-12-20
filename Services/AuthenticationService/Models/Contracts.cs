using System.ComponentModel.DataAnnotations;

namespace iTutor.AuthenticationService.Models;

public sealed record RegisterRequest(
    [Required, StringLength(50, MinimumLength = 3), RegularExpression(@"^[A-Za-z0-9._-]+$")] string UserName,
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(50, MinimumLength = 8)] string Password,
    string CaptchaId = "",
    string CaptchaAnswer = "");

/// <summary>Username or email plus password.</summary>
public sealed record LoginRequest(
    [Required, StringLength(80, MinimumLength = 3)] string Username,   // the sign-in page allows up to 80 characters
    [Required, StringLength(80, MinimumLength = 1)] string Password,
    [Required, StringLength(64, MinimumLength = 32)] string CaptchaId,
    [Required, StringLength(6, MinimumLength = 6)] string CaptchaAnswer);

public sealed record RefreshRequest(
    [Required, StringLength(512, MinimumLength = 40)] string RefreshToken);

/// <summary>Request a sign-in code to be emailed to this address.</summary>
public sealed record EmailCodeRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    string CaptchaId = "",
    string CaptchaAnswer = "");

/// <summary>An email address and the 6-digit code that was emailed to it.</summary>
public sealed record VerifyCodeRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, RegularExpression(@"^\d{6}$")] string Code);

/// <summary>Asks for a password-reset code to be emailed. The CAPTCHA stops automated requests.</summary>
public sealed record ForgotPasswordRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(64, MinimumLength = 32)] string CaptchaId,
    [Required, StringLength(6, MinimumLength = 6)] string CaptchaAnswer);

/// <summary>The email address, the 6-digit reset code that was emailed to it, and the new password.</summary>
public sealed record ResetPasswordRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, RegularExpression(@"^\d{6}$")] string Code,
    [Required, StringLength(128, MinimumLength = 8)] string NewPassword);

/// <summary>Google access token obtained by the web app after the user approved sign-in with Gmail.</summary>
public sealed record GoogleSignInRequest(
    [Required, StringLength(2048, MinimumLength = 10)] string AccessToken);

public sealed record TokenResponse(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresIn,
    bool MustChangePassword = false,
    bool ProfileRequired = false);

public sealed record ChangePasswordRequest(
    [Required, StringLength(128, MinimumLength = 1)] string CurrentPassword,
    [Required, StringLength(128, MinimumLength = 8)] string NewPassword);

public sealed record AdminUserSearchRequest([Required, StringLength(256, MinimumLength = 3)] string Query);

public sealed record AdminResetPasswordRequest([Required, StringLength(128, MinimumLength = 8)] string NewPassword);

public sealed record AdminUserSummary(int Id, string UserName, string Email, string? MobileNumber, bool IsActive, bool MustChangePassword);

public enum AuthStatus
{
    Ok,
    Invalid,
    Expired,
    Revoked,
    ReuseDetected,
    Conflict,
    ValidationFailed,
    RateLimited
}

public sealed record AuthOutcome(
    AuthStatus Status,
    TokenResponse? Tokens = null,
    int? UserId = null,
    string? Message = null,
    // Developer testing only: the emailed code, set only when SHOW_OTP_IN_UI is YES or Y.
    string? DevCode = null);

/// <summary>A user as the admin User Management page shows them.</summary>
public sealed record AdminUserDetail(int Id, string UserName, string Email, string? MobileNumber, bool IsActive, bool MustChangePassword, DateTime CreatedAt);

/// <summary>Search by "email", "userid" or "mobile".</summary>
public sealed record AdminManageSearchRequest([Required, StringLength(20)] string By, [Required, StringLength(256, MinimumLength = 1)] string Query);

public sealed record AdminSetActiveRequest(bool Active);

public sealed record AdminCreateUserRequest(
    [Required, StringLength(64, MinimumLength = 3)] string UserName,
    [Required, StringLength(254)] string Email,
    [StringLength(20)] string? MobileNumber,
    [Required, StringLength(128, MinimumLength = 8)] string Password);

/// <summary>The details the signed-in user saves. Every field is required.</summary>
public sealed record ProfileRequest(string? MobileNumber, string? FirstName, string? LastName, string? Gender, string? Address, string? City, string? State, string? Pin);

/// <summary>The signed-in user's own saved details (GET api/auth/me/profile).</summary>
public sealed record ProfileResponse(string UserName, string Email, string? MobileNumber, string? FirstName, string? LastName,
    string? Gender, string? Address, string? City, string? State, string? Pin);
