namespace iTutor.Web.Models;

/// <summary>One link in the student dashboard sidebar. Disabled links are hidden from students.</summary>
public sealed record SidebarLink(string Id, string? GroupName, string Controller, string Action, string Icon, string Name, string Description, string CssClass, int SortOrder, bool IsEnabled = true);

/// <summary>A sidebar heading and its links, in display order.</summary>
public sealed record SidebarGroup(string? Heading, IReadOnlyList<SidebarLink> Items);

/// <summary>Link id -> plan codes that show it (dbo.SidebarLinkPlans). Available is false before script 046 has run.</summary>
public sealed record PlanLinkMatrix(bool Available, Dictionary<string, List<string>> Plans);

/// <summary>One plan column on Admin > Plan Links: its code ("free" for no paid plan) and name.</summary>
public sealed record PlanColumn(string Code, string Label);

/// <summary>Editable text of the Welcome page for members without a paid plan (dbo.WelcomePage).</summary>
public sealed record WelcomePageText(string Heading, string Message, string ButtonText);

/// <summary>Study/Welcome: shown to members without a paid plan.</summary>
public sealed class WelcomeViewModel
{
    public WelcomePageText Text { get; init; } = iTutor.Web.Services.PlanLinkStore.DefaultWelcome;
    public IReadOnlyList<SidebarLink> FreeLinks { get; init; } = [];
    public IReadOnlyList<PaymentPlanRow> Plans { get; init; } = [];

    /// <summary>"free", "starter", "premium" or "advance".</summary>
    public string PlanCode { get; init; } = "free";
}

/// <summary>Study/Locked: a page the member's plan does not include, and the plans that do include it.</summary>
public sealed class LockedPageViewModel
{
    public required SidebarLink Link { get; init; }
    public required string CurrentPlanName { get; init; }
    public bool IsFree { get; init; }
    public IReadOnlyList<PaymentPlanRow> Plans { get; init; } = [];
}
