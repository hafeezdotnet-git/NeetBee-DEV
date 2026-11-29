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
}
