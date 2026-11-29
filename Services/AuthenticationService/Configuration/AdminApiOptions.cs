namespace iTutor.AuthenticationService.Configuration;

/// <summary>Shared secret for the admin endpoints. The Web app sends it in the X-Admin-Key header.
/// Leave empty to disable the admin endpoints. Set it with user secrets or an environment variable, never in source.</summary>
public sealed class AdminApiOptions
{
    public const string SectionName = "AdminApi";

    public string? Key { get; set; }
}
