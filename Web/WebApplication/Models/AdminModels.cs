using System.ComponentModel.DataAnnotations;

namespace iTutor.Web.Models;

/// <summary>Admin sign-in settings from the "Admin" configuration section.
/// Set them with user secrets or environment variables. Never put a password in source code.</summary>
public sealed class AdminOptions
{
    public const string SectionName = "Admin";

    /// <summary>The admin user name.</summary>
    public string? UserName { get; set; }

    /// <summary>PBKDF2 hash of the admin password, in the form produced by AdminPasswordHasher.Hash.</summary>
    public string? PasswordHash { get; set; }
}

public sealed class AdminLoginForm
{
    [Required, StringLength(100)]
    public string UserName { get; set; } = "";

    [Required, StringLength(200), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string CaptchaId { get; set; } = "";

    public string CaptchaImage { get; set; } = "";

    [Required(ErrorMessage = "Enter the characters shown."), StringLength(6, MinimumLength = 6, ErrorMessage = "Enter exactly 6 characters.")]
    public string CaptchaAnswer { get; set; } = "";
}

/// <summary>Change Password form for the signed-in admin.</summary>
public sealed class AdminChangePasswordForm
{
    [Required(ErrorMessage = "Enter your current password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Enter a new password.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 128 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "Re-enter the new password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}
