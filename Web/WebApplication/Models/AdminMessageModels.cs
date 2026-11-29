using Microsoft.AspNetCore.Http;
namespace iTutor.Web.Models;

/// <summary>A user found by search or chosen as a recipient.</summary>
public sealed record UserMatch(int Id, string UserName, string Email, string? MobileNumber);

/// <summary>One line of the sent-messages list.</summary>
public sealed record BatchSummary(long Id, string Audience, string Subject, int RecipientCount, string SentBy, DateTime CreatedUtc);

/// <summary>Everything the admin Messages pages show and post back.</summary>
public sealed class AdminMessagesViewModel
{
    /// <summary>The statuses an admin can set on a user's message.</summary>
    public static readonly string[] TicketStatuses = ["Open", "In Progress", "Closed"];

    public string Query { get; set; } = string.Empty;

    /// <summary>Status filter on the inbox. Empty means all statuses.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Category filter on the inbox. Empty means all categories.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Date filter on the inbox: empty (all time), today, 7d or 30d.</summary>
    public string Range { get; set; } = string.Empty;

    /// <summary>Chosen user ids, comma separated. Carried through the form so the choice survives a search.</summary>
    public string Selected { get; set; } = string.Empty;

    /// <summary>Single, Multiple or All.</summary>
    public string Audience { get; set; } = "Single";

    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    /// <summary>Files chosen on the Compose page. Saved with the message.</summary>
    public List<IFormFile>? Attachments { get; set; }

    public int? AddId { get; set; }

    public int? RemoveId { get; set; }

    public IReadOnlyList<UserMatch> Results { get; set; } = Array.Empty<UserMatch>();

    public IReadOnlyList<UserMatch> Recipients { get; set; } = Array.Empty<UserMatch>();

    public IReadOnlyList<BatchSummary> Batches { get; set; } = Array.Empty<BatchSummary>();

    /// <summary>The tickets on the current inbox page.</summary>
    public IReadOnlyList<HelpDeskTicket> Tickets { get; set; } = Array.Empty<HelpDeskTicket>();

    /// <summary>Users behind the tickets on this page, keyed by user name, for email and mobile.</summary>
    public IReadOnlyDictionary<string, UserMatch> UsersByName { get; set; } = new Dictionary<string, UserMatch>();

    /// <summary>How many tickets exist before any filter is applied.</summary>
    public int TotalTicketCount { get; set; }

    /// <summary>How many tickets match the current filters.</summary>
    public int FilteredCount { get; set; }

    public int OpenCount { get; set; }

    public int InProgressCount { get; set; }

    public int ClosedCount { get; set; }

    public int Page { get; set; } = 1;

    public int TotalPages { get; set; } = 1;

    public int ActiveUserCount { get; set; }

    public string? Error { get; set; }

    public string? Notice { get; set; }
}

/// <summary>A message an admin sent to this student, shown on the Helpdesk page.</summary>
public sealed record AdminInboxMessage(long Id, string Subject, string Body, string SentBy, DateTime CreatedUtc);

/// <summary>One message batch in the Sent Messages list.</summary>
public sealed record SentBatch(long Id, string Audience, string Subject, string Body, int RecipientCount, string SentBy, DateTime CreatedUtc);

/// <summary>Totals shown on the Sent Messages cards.</summary>
public sealed record SentStats(int Total, int UniqueRecipients, int ThisMonth);

/// <summary>Everything the Sent Messages page shows and posts back.</summary>
public sealed class SentMessagesViewModel
{
    public string Query { get; set; } = string.Empty;

    /// <summary>Single, Multiple or All. Empty means all recipients.</summary>
    public string Audience { get; set; } = string.Empty;

    /// <summary>Date filter: empty (all time), today, 7d or 30d.</summary>
    public string Range { get; set; } = string.Empty;

    public int Page { get; set; } = 1;

    public int TotalPages { get; set; } = 1;

    public int Total { get; set; }

    public IReadOnlyList<SentBatch> Items { get; set; } = Array.Empty<SentBatch>();

    public SentStats Stats { get; set; } = new(0, 0, 0);

    public string? Error { get; set; }

    public string? Notice { get; set; }
}
