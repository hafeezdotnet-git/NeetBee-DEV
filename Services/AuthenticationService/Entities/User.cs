namespace iTutor.AuthenticationService.Entities;

public sealed class User
{
    public int Id { get; set; }

    /// <summary>Stored lower-case. Unique.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Stored lower-case. Unique.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// ASP.NET Core PasswordHasher (PBKDF2, salted) output. Never the plain password.
    /// Null for accounts created with Gmail (Google) sign-in, which have no password.
    /// </summary>
    public string? PasswordHash { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Digits only, e.g. 9876543210. Optional. Used by admin search.</summary>
    public string? MobileNumber { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    /// <summary>Male, Female or Other.</summary>
    public string? Gender { get; set; }

    public string? Address { get; set; }

    public string? City { get; set; }

    public string? State { get; set; }

    /// <summary>Six-digit PIN code.</summary>
    public string? Pin { get; set; }

    /// <summary>When true, the user must choose a new password before using the app.</summary>
    public bool MustChangePassword { get; set; }

    public DateTime CreatedAt { get; set; }
}
