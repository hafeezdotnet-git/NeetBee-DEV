using iTutor.Web.Services;

namespace iTutor.Web.Models;

/// <summary>State for the admin Reset Password screen.</summary>
public sealed class AdminResetViewModel
{
    public string Query { get; set; } = string.Empty;

    public IReadOnlyList<AdminUserMatch>? Results { get; set; }

    public string? Error { get; set; }

    /// <summary>Set only right after a successful reset, so the helpdesk user can read it on screen.</summary>
    public string? ResetUserName { get; set; }

    public string? TemporaryPassword { get; set; }
}
