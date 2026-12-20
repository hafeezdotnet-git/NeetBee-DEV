namespace iTutor.Web.Models;

/// <summary>One payment plan (IsActive false = hidden from members; existing members keep it) from dbo.PaymentPlans, as shown on the member Plans and Pricing page and at Checkout.</summary>
public sealed record PaymentPlanRow(
    string Key,
    string Name,
    string Subtitle,
    string HeaderText,
    int OldPriceRupees,
    int PriceRupees,
    bool IsFeatured,
    IReadOnlyList<string> Features,
    string? UpgradeToKey,
    int SortOrder,
    bool IsActive = true);
