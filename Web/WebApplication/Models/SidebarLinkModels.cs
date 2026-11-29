namespace iTutor.Web.Models;

/// <summary>One link in the student dashboard sidebar. Disabled links are hidden from students.</summary>
public sealed record SidebarLink(string Id, string? GroupName, string Controller, string Action, string Icon, string Name, string Description, string CssClass, int SortOrder, bool IsEnabled = true);

/// <summary>A sidebar heading and its links, in display order.</summary>
public sealed record SidebarGroup(string? Heading, IReadOnlyList<SidebarLink> Items);
