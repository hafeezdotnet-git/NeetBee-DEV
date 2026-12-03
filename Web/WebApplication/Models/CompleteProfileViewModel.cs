namespace iTutor.Web.Models;

/// <summary>The form on the complete-profile page.</summary>
public sealed class CompleteProfileViewModel
{
    public string MobileNumber { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Gender { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Pin { get; set; } = string.Empty;
}
