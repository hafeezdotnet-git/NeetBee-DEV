namespace iTutor.Web.Models;

/// <summary>One row in the email templates grid.</summary>
public sealed record EmailTemplateRow(
    int Id,
    string Name,
    string Subject,
    string HtmlContent,
    bool IsActive,
    string CreatedBy,
    DateTime CreatedUtc,
    string? ModifiedBy,
    DateTime? ModifiedUtc,
    string? SmsText);

/// <summary>A full template, loaded for the View popup.</summary>
public sealed record EmailTemplateDetail(int Id, string Name, string Subject, string HtmlContent, string? SmsText);
