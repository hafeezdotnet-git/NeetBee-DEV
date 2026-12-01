using Microsoft.AspNetCore.Http;

namespace iTutor.Web.Models;

/// <summary>One WhatsApp message (dbo.WhatsAppMessages). Direction is "in" for received and "out" for sent.</summary>
public sealed record WhatsAppMessageRow(long Id, string WaId, string Direction, string Body, string? Status, string? SentBy, DateTime CreatedAt);

/// <summary>A user with a mobile number who can receive WhatsApp messages.</summary>
public sealed record WhatsAppRecipient(int UserId, string UserName, string MobileNumber);

public sealed record WhatsAppInboxPage(IReadOnlyList<WhatsAppMessageRow> Messages, bool IsConfigured, string? LoadError = null);

public sealed record WhatsAppSendPage(IReadOnlyList<WhatsAppRecipient> Recipients, bool IsConfigured, string? Error = null);

/// <summary>
/// The compose form. Audience: "selected" (ticked users), "all" (every user with a number) or "single" (one number typed in).
/// Content: text, an image, or an image with text. At least one of Message and Image is required.
/// </summary>
public sealed class WhatsAppSendForm
{
    public string Audience { get; set; } = "selected";
    public List<int> UserIds { get; set; } = [];
    public string? SingleNumber { get; set; }
    public string? Message { get; set; }
    public IFormFile? Image { get; set; }
    public bool Confirm { get; set; }
}
