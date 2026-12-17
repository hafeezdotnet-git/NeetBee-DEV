namespace iTutor.Web.Models;

/// <summary>The choices for an offer. The values are stored in dbo.Offers and sent to js/offers.js.</summary>
public static class OfferOptions
{
    public const string Image = "image";
    public const string Html = "html";
    public const string Interstitial = "interstitial";
    public const string Bottom = "bottom";

    public const int MaxTitleLength = 120;
    public const int MaxLinkLength = 500;
    public const int MaxHtmlLength = 50_000;
    public const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>The positions with their recommended size, the size for mobile-only offers, and the smallest and largest size allowed, in pixels.</summary>
    public static readonly IReadOnlyList<OfferPlacement> Placements =
    [
        new("top", "Top", "Bar above the page header; several ads slide", 1200, 90, 640, 200, 300, 1920, 50, 300),
        new(Bottom, "Bottom", "Bar at the bottom of the screen; one ad only", 970, 90, 640, 160, 300, 1920, 50, 250),
        new(Interstitial, "Interstitial", "Pop-up after login, once per visit", 800, 600, 600, 800, 250, 1200, 200, 900)
    ];

    public static readonly IReadOnlyList<OfferChoice> Audiences =
        [new("before", "Before login"), new("after", "After login"), new("both", "Both")];

    public static readonly IReadOnlyList<OfferChoice> Devices =
        [new("mobile", "Mobile only"), new("web", "Web only"), new("both", "Both")];

    public static OfferPlacement? Placement(string? value) => Placements.FirstOrDefault(p => p.Value == value);

    public static string AudienceLabel(string value) => value == "both" ? "Before and after login" : Audiences.FirstOrDefault(a => a.Value == value)?.Label ?? value;

    public static string DeviceLabel(string value) => value == "both" ? "Mobile and web" : Devices.FirstOrDefault(d => d.Value == value)?.Label ?? value;
}

public sealed record OfferChoice(string Value, string Label);

public sealed record OfferPlacement(
    string Value, string Label, string Hint, int Width, int Height, int MobileWidth, int MobileHeight,
    int MinWidth, int MaxWidth, int MinHeight, int MaxHeight);

/// <summary>One offer without its image bytes (dbo.Offers, script 043).</summary>
public sealed record Offer(
    int Id, string Title, string Placement, string Audience, string Device, string ContentType,
    string? LinkUrl, string? HtmlContent, int Width, int Height,
    DateOnly StartDate, DateOnly EndDate, bool IsActive, DateTime UpdatedUtc)
{
    /// <summary>Enabled, and today is within its dates (both days included).</summary>
    public bool IsLiveOn(DateOnly today) => IsActive && today >= StartDate && today <= EndDate;

    /// <summary>Whether this visitor may see it. Pop-ups are only for signed-in members, whatever the saved audience.</summary>
    public bool IsFor(bool signedIn) =>
        signedIn ? Audience is "after" or "both" || Placement == OfferOptions.Interstitial
                 : Audience is "before" or "both" && Placement != OfferOptions.Interstitial;

    /// <summary>
    /// Only one bottom ad is allowed at a time: true when both are enabled bottom ads that the same visitor
    /// could see on the same day, from today on (their dates, login audience and device all overlap).
    /// </summary>
    public bool ClashesWith(Offer other, DateOnly today)
    {
        static bool Shared(string a, string b) => a == b || a == "both" || b == "both";
        var from = StartDate > other.StartDate ? StartDate : other.StartDate;
        var to = EndDate < other.EndDate ? EndDate : other.EndDate;
        return Id != other.Id && Placement == OfferOptions.Bottom && other.Placement == OfferOptions.Bottom
            && IsActive && other.IsActive && from <= to && to >= today
            && Shared(Audience, other.Audience) && Shared(Device, other.Device);
    }

    public string StatusOn(DateOnly today) =>
        today > EndDate ? "Ended" : !IsActive ? "Disabled" : today < StartDate ? "Scheduled" : "Live";
}

/// <summary>One row of an offer's history (dbo.OfferHistory, script 044).</summary>
public sealed record OfferHistoryRow(
    int OfferId, string Action, string Title, string Placement, string Audience, string Device, int Width, int Height,
    DateOnly StartDate, DateOnly EndDate, string? Changes, string? ChangedBy, DateTime ChangedUtc);

/// <summary>A page of history: all offers, or one when OfferId is set.</summary>
public sealed record OfferHistoryView(IReadOnlyList<OfferHistoryRow> Items, int? OfferId, int Page, bool HasMore, string? Error = null);

public sealed record OfferImage(byte[] Data, string ContentType);

/// <summary>The Add / Edit offer form.</summary>
public sealed class OfferForm
{
    public int Id { get; set; }
    public string? Title { get; set; }
    public string? Placement { get; set; } = "top";
    public string? Audience { get; set; } = "both";
    public string? Device { get; set; } = "both";
    public string? ContentType { get; set; } = OfferOptions.Image;
    public string? LinkUrl { get; set; }
    public string? HtmlContent { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>The offers list, and the message shown when it could not be loaded.</summary>
public sealed record OfferListView(IReadOnlyList<Offer> Items, DateOnly Today, string? Error = null);

/// <summary>The form with what the page needs around it. BottomAds: the other enabled bottom ads, as JSON, for the check in js/admin-offers.js.</summary>
public sealed record OfferEditView(OfferForm Form, bool HasImage, IReadOnlyList<string> Errors, string BottomAds);
