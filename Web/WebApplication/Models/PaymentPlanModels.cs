namespace iTutor.Web.Models;

/// <summary>One payment plan from dbo.PaymentPlans, as shown on the member Plans and Pricing page and at Checkout.</summary>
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
    int SortOrder);
