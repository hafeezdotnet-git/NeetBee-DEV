using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;

namespace iTutor.Web.Models;

/// <summary>One saved version of the Checkout Terms and Conditions (dbo.CheckoutTerms).</summary>
public sealed record CheckoutTermsVersion(
    int Version,
    IReadOnlyList<string> Terms,
    string ChangeNote,
    string CreatedBy,
    DateTime CreatedUtc);

/// <summary>One row of the history on Admin > Terms & Conditions: a version and what changed from the one before it.</summary>
public sealed record CheckoutTermsHistoryItem(
    CheckoutTermsVersion Item,
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Removed,
    bool IsCurrent);

public sealed class AdminTermsViewModel
{
    public required CheckoutTermsVersion Current { get; init; }
    public required IReadOnlyList<CheckoutTermsHistoryItem> History { get; init; }
    /// <summary>False until Database\051_checkout_terms.sql has run: the page then shows the built-in terms and cannot save.</summary>
    public bool TableReady { get; init; }
}

/// <summary>
/// Turns one line of terms into safe HTML. Everything is HTML-encoded; the only markup allowed is a link written as
/// [link text](https://example.com) or [link text](/path). The same rules are used by the admin live preview (JavaScript).
/// </summary>
public static partial class TermsText
{
    public const int MaxTerms = 30;
    public const int MaxTermLength = 600;

    [GeneratedRegex(@"\[([^\]\[]{1,120})\]\(((?:https?://|/)[^\s()<>""']{0,400})\)")]
    private static partial Regex LinkPattern();

    public static IHtmlContent Render(string line)
    {
        var encoded = WebUtility.HtmlEncode(line);
        var html = LinkPattern().Replace(encoded, m =>
        {
            var url = m.Groups[2].Value;
            var external = url.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            return $"<a class=\"co-link\" href=\"{url}\"{(external ? " target=\"_blank\" rel=\"noopener noreferrer\"" : "")}>{m.Groups[1].Value}</a>";
        });
        return new HtmlString(html);
    }

    /// <summary>Splits text into terms: one per line, blank lines dropped, a leading "1." or "-" removed.</summary>
    public static IReadOnlyList<string> Split(string? text) =>
        (text ?? string.Empty)
            .Replace("\r", string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => Regex.Replace(l, @"^(\d{1,2}[.)]|[-*•])\s+", string.Empty).Trim())
            .Where(l => l.Length > 0)
            .ToList();
}
