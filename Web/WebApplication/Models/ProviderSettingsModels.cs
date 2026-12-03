namespace iTutor.Web.Models;

/// <summary>Outgoing email (SMTP) settings from dbo.EmailSettings. The password itself is never shown.</summary>
public sealed record EmailProviderSettings(
    string Host,
    int Port,
    bool UseSsl,
    string UserName,
    string FromAddress,
    string FromName,
    bool HasPassword,
    string? ModifiedBy,
    DateTime ModifiedUtc,
    bool IsEnabled);

/// <summary>SMS and WhatsApp provider settings from dbo.MessagingSettings. The auth token itself is never shown.</summary>
public sealed record MessagingProviderSettings(
    string Provider,
    string AccountSid,
    string SmsFrom,
    string WhatsAppFrom,
    string BaseUrl,
    bool HasAuthToken,
    string? ModifiedBy,
    DateTime ModifiedUtc,
    bool IsEnabled);
