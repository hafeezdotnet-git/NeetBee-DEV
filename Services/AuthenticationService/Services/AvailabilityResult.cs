namespace iTutor.AuthenticationService.Services;

/// <summary>Whether a user name or email address is already registered. Used by the sign-up page as the user types.</summary>
public sealed record AvailabilityResult(bool UserNameTaken, bool EmailTaken);

/// <summary>The user name and email address to check.</summary>
public sealed record AvailabilityRequest(string? UserName, string? Email);
