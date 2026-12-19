namespace iTutor.Web.Models;

/// <summary>A sub user row on the Sub Users page.</summary>
public sealed record AdminSubUserRow(int Id, string UserName, string Email, string Role, bool CanResetPassword, bool CanMessages, bool CanEmailUsers, bool IsActive, string CreatedBy, DateTime CreatedUtc);

/// <summary>What the sign-in needs to check a sub user's password, role and features.</summary>
public sealed record AdminSubUserLogin(int Id, string UserName, string PasswordHash, string Role, bool CanResetPassword, bool CanMessages, bool CanEmailUsers, bool IsActive, string Email = "");

/// <summary>A user who can receive an email.</summary>
public sealed record EmailRecipient(int Id, string UserName, string Email);

/// <summary>The result of sending email through the notification service.</summary>
public sealed record EmailSendResult(int Sent, int Failed, string? Error);
