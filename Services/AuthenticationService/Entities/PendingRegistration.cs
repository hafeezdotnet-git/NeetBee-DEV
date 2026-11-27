namespace iTutor.AuthenticationService.Entities;

/// <summary>
/// A sign-up that is waiting for its email code. It becomes a User only after the code is confirmed.
/// The password is kept as a hash, never in plain text.
/// </summary>
public sealed class PendingRegistration
{
    public long Id { get; set; }

    /// <summary>Stored lower-case.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Stored lower-case. One pending sign-up per address.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>ASP.NET PasswordHasher output. Never the plain password.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }
}
