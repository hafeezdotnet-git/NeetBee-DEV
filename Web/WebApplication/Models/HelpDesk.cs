using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace iTutor.Web.Models;

/// <summary>The choices offered on the helpdesk form, and the limits for screenshots.</summary>
public static class HelpDeskOptions
{
    public static readonly IReadOnlyList<string> Categories =
        ["Account", "Payments", "Courses", "Mock tests", "Video / Audio", "Questions and answers", "Technical issue", "Other"];

    public static readonly IReadOnlyList<string> Priorities = ["Low", "Normal", "High"];

    public static readonly IReadOnlyList<string> AllowedExtensions = [".png", ".jpg", ".jpeg", ".gif", ".pdf"];

    public const long MaxImageBytes = 5 * 1024 * 1024;
}

/// <summary>A support ticket raised by a student.</summary>
public sealed record HelpDeskTicket(
    Guid Id,
    string UserName,
    string Subject,
    string Category,
    string Priority,
    string Description,
    string Status,
    DateTime CreatedUtc,
    string? AttachmentFile,
    string? AttachmentName,
    IReadOnlyList<HelpDeskReply>? Replies = null)
{
    /// <summary>Replies in the order they were sent. Empty for tickets without replies.</summary>
    public IReadOnlyList<HelpDeskReply> AllReplies => Replies ?? [];

    /// <summary>When the ticket last changed: the latest reply, or the time it was raised.</summary>
    public DateTime LastUpdatedUtc => AllReplies.Count == 0 ? CreatedUtc : AllReplies.Max(r => r.CreatedUtc);

    /// <summary>Short reference shown to the student, for example HD-3F9A2C.</summary>
    public string Code => "HD-" + Id.ToString("N")[..6].ToUpperInvariant();
}

/// <summary>A reply on a ticket, from the student or from support.</summary>
public sealed record HelpDeskReply(Guid Id, string Author, string Message, DateTime CreatedUtc,
    string? AttachmentFile = null, string? AttachmentName = null);

/// <summary>The raise-ticket form. The screenshot is optional.</summary>
public sealed class RaiseTicketForm
{
    [Required(ErrorMessage = "Enter a subject.")]
    [StringLength(150, ErrorMessage = "The subject can be at most 150 characters.")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "Choose a category.")]
    public string Category { get; set; } = string.Empty;

    [Required(ErrorMessage = "Choose a priority.")]
    public string Priority { get; set; } = "Normal";

    [Required(ErrorMessage = "Describe the problem.")]
    [StringLength(1000, ErrorMessage = "The description can be at most 1000 characters.")]
    public string Description { get; set; } = string.Empty;

    public IFormFile? Image { get; set; }
}

/// <summary>The helpdesk tickets page: the student's tickets and a message after raising one.</summary>
/// <summary>The tickets page: one page of the filtered tickets, the filter values and the status totals.</summary>
public sealed class TicketListView
{
    public IReadOnlyList<HelpDeskTicket> Items { get; init; } = [];
    public int FilteredCount { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 5;
    public string Query { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string Priority { get; init; } = string.Empty;
    public string Period { get; init; } = string.Empty;
    public int Total { get; init; }
    public int Resolved { get; init; }
    public int InProgress { get; init; }
    public int Open { get; init; }
    public string? Message { get; init; }
    public IReadOnlyList<AdminInboxMessage> AdminMessages { get; init; } = [];

    public int PageCount => Math.Max(1, (int)Math.Ceiling(FilteredCount / (double)PageSize));
    public int FirstShown => FilteredCount == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int LastShown => Math.Min(Page * PageSize, FilteredCount);
}
