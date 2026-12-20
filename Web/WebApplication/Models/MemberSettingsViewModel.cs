using iTutor.Web.Services;

namespace iTutor.Web.Models;

/// <summary>Study/Settings: the signed-in member's own profile and plan.</summary>
public sealed class MemberSettingsViewModel
{
    public string UserName { get; set; } = string.Empty;

    /// <summary>Null when it could not be loaded (see <see cref="LoadError"/>).</summary>
    public MemberProfile? Profile { get; set; }

    /// <summary>"free", "starter", "premium" or "advance".</summary>
    public string PlanCode { get; set; } = "free";

    public string? LoadError { get; set; }

    public string FullName =>
        string.Join(' ', new[] { Profile?.FirstName, Profile?.LastName }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } name
            ? name
            : UserName;

    public string Initials =>
        string.Concat(FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));

    /// <summary>The plan's name from Admin > Payment Plans; null for members without a paid plan.</summary>
    public string? PlanName { get; set; }

    public string PlanLabel => PlanName is { Length: > 0 } name ? $"{name} Member" : "Free Member";

    /// <summary>Share of the eight profile details that are filled in.</summary>
    public int CompletionPercent
    {
        get
        {
            if (Profile is null) return 0;
            var fields = new[] { Profile.MobileNumber, Profile.FirstName, Profile.LastName, Profile.Gender, Profile.Address, Profile.City, Profile.State, Profile.Pin };
            return (int)Math.Round(100.0 * fields.Count(f => !string.IsNullOrWhiteSpace(f)) / fields.Length);
        }
    }
}
