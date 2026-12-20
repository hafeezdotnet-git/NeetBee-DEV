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

    /// <summary>Where the main admin's sign-in code (OTP) is emailed. Required: without it the main admin cannot sign in.</summary>
    public string? Email { get; set; }

    /// <summary>
    /// Emergency switch. True (the default): every admin sign-in needs the emailed code. Set Admin__RequireEmailCode=false
    /// in Web.config only while email is broken, to get into the admin portal and fix it; then remove it again.
    /// </summary>
    public bool RequireEmailCode { get; set; } = true;
}

/// <summary>Second sign-in step: the 6-digit code emailed to the admin.</summary>
public sealed class AdminOtpForm
{
    [Required(ErrorMessage = "Enter the 6-digit code from the email.")]
    [RegularExpression(@"^\s*\d{6}\s*$", ErrorMessage = "Enter the 6-digit code from the email.")]
    public string Code { get; set; } = "";

    /// <summary>The address the code went to, partly hidden.</summary>
    public string MaskedEmail { get; set; } = "";

    /// <summary>A note such as "A new code has been sent."</summary>
    public string? Info { get; set; }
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

/// <summary>Admin > Plan Links page.</summary>
public sealed class AdminPlanLinksViewModel
{
    public IReadOnlyList<SidebarLink> Links { get; set; } = [];

    /// <summary>"No plan (free)" and every payment plan, in display order: one column each.</summary>
    public IReadOnlyList<PlanColumn> Plans { get; set; } = [];

    /// <summary>Null before Database\046_sidebar_link_plans.sql has run (then every plan sees every link).</summary>
    public PlanLinkMatrix? Matrix { get; set; }

    public WelcomePageText Welcome { get; set; } = iTutor.Web.Services.PlanLinkStore.DefaultWelcome;

    public string? LoadError { get; set; }
}
