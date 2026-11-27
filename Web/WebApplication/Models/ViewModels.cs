using System.ComponentModel.DataAnnotations;

namespace iTutor.Web.Models;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Enter your email or username.")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Enter 3 to 50 characters.")]
    [Display(Name = "Email or username")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your password.")]
    [StringLength(50, ErrorMessage = "Password must be 50 characters or fewer.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the characters shown.")]
    [StringLength(6, MinimumLength = 6, ErrorMessage = "Enter exactly 6 characters.")]
    public string CaptchaAnswer { get; set; } = string.Empty;

    public string CaptchaId { get; set; } = string.Empty;
    public string CaptchaImage { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

/// <summary>Step 1 of a password reset: the account's email address, plus the security check.</summary>
public sealed class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the characters shown.")]
    [StringLength(6, MinimumLength = 6, ErrorMessage = "Enter exactly 6 characters.")]
    public string CaptchaAnswer { get; set; } = string.Empty;

    public string CaptchaId { get; set; } = string.Empty;
    public string CaptchaImage { get; set; } = string.Empty;
}

/// <summary>Step 2 of a password reset: the emailed code and the new password.</summary>
public sealed class ResetPasswordViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the 6-digit code from your email.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Enter the 6-digit code from your email.")]
    [Display(Name = "Reset code")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a new password.")]
    [StringLength(50, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 50 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm your new password.")]
    [StringLength(50, ErrorMessage = "Password must be 50 characters or fewer.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class RegisterViewModel
{
    [Required(ErrorMessage = "Choose a username.")]
    [StringLength(50, MinimumLength = 3)]
    [RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "Use letters, numbers, dots, dashes or underscores.")]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Create a password.")]
    [StringLength(50, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 50 characters.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm your password.")]
    [StringLength(50, ErrorMessage = "Password must be 50 characters or fewer.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the characters shown.")]
    [StringLength(6, MinimumLength = 6, ErrorMessage = "Enter exactly 6 characters.")]
    [Display(Name = "Security check")]
    public string CaptchaAnswer { get; set; } = string.Empty;

    public string CaptchaId { get; set; } = string.Empty;
    public string CaptchaImage { get; set; } = string.Empty;
}

public sealed class DashboardViewModel
{
    public string UserName { get; set; } = string.Empty;

    /// <summary>Learning progress for the signed-in student (from IStudentProgressService).</summary>
    public StudentProgress Progress { get; set; } = StudentProgress.Empty;
}
