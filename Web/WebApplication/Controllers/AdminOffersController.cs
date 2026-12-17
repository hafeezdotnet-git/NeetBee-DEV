using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin > Offers &amp; Ads: add, edit, enable or disable, and delete the offers shown on the website. Full admins only.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin", Policy = "AdminFull")]
[Route("Admin/Offers")]
public sealed class AdminOffersController(OfferStore offers, PlannerClock clock, ILogger<AdminOffersController> logger) : Controller
{
    private const string DatabaseError =
        "Offers could not be loaded or saved. Check that the database is running and that Database\\043_offers.sql has been run.";

    // Scripts never run inside an offer (js/offers.js shows it in a sandboxed frame), so say so instead of saving HTML that will not work.
    private static readonly Regex ScriptPattern = new(
        @"<script\b|javascript\s*:|<[^>]+\son[a-z]+\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try
        {
            return View(new OfferListView(await offers.ListAsync(ct), clock.Today));
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Offers could not be loaded.");
            return View(new OfferListView([], clock.Today, DatabaseError));
        }
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(CancellationToken ct)
    {
        var size = OfferOptions.Placements[0];
        return await FormAsync(new OfferForm
        {
            Width = size.Width,
            Height = size.Height,
            StartDate = clock.Today,
            EndDate = clock.Today.AddDays(7),
            IsActive = true
        }, false, [], ct);
    }

    [HttpGet("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        try
        {
            if (await offers.GetAsync(id, ct) is not { } o) return Back("Error", "That offer could not be found.");
            return await FormAsync(new OfferForm
            {
                Id = o.Id, Title = o.Title, Placement = o.Placement, Audience = o.Audience, Device = o.Device,
                ContentType = o.ContentType, LinkUrl = o.LinkUrl, HtmlContent = o.HtmlContent,
                Width = o.Width, Height = o.Height, StartDate = o.StartDate, EndDate = o.EndDate, IsActive = o.IsActive
            }, o.ContentType == OfferOptions.Image, [], ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Offer {OfferId} could not be loaded.", id);
            return Back("Error", DatabaseError);
        }
    }

    [HttpPost("save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(OfferForm form, IFormFile? imageFile, CancellationToken ct)
    {
        try
        {
            var existing = form.Id == 0 ? null : await offers.GetAsync(form.Id, ct);
            if (form.Id != 0 && existing is null) return Back("Error", "That offer could not be found.");
            var hasImage = existing?.ContentType == OfferOptions.Image;

            var errors = new List<string>();
            var title = (form.Title ?? string.Empty).Trim();
            var link = (form.LinkUrl ?? string.Empty).Trim();
            var html = (form.HtmlContent ?? string.Empty).Trim();
            var isImage = form.ContentType == OfferOptions.Image;
            var placement = OfferOptions.Placement(form.Placement);
            if (placement?.Value == OfferOptions.Interstitial) form.Audience = "after";   // pop-ups show only after login

            if (title.Length is 0 or > OfferOptions.MaxTitleLength)
                errors.Add($"The offer name must be 1 to {OfferOptions.MaxTitleLength} characters.");
            if (placement is null)
                errors.Add("Choose a position: top, bottom or interstitial.");
            if (!OfferOptions.Audiences.Any(a => a.Value == form.Audience))
                errors.Add("Choose who sees the offer: before login, after login or both.");
            if (!OfferOptions.Devices.Any(d => d.Value == form.Device))
                errors.Add("Choose where the offer shows: mobile, web or both.");

            if (placement is not null)
            {
                if (form.Width is not { } w || w < placement.MinWidth || w > placement.MaxWidth)
                    errors.Add($"The width for {placement.Label} must be {placement.MinWidth} to {placement.MaxWidth} pixels.");
                if (form.Height is not { } h || h < placement.MinHeight || h > placement.MaxHeight)
                    errors.Add($"The height for {placement.Label} must be {placement.MinHeight} to {placement.MaxHeight} pixels.");
            }

            if (form.StartDate is null || form.EndDate is null)
                errors.Add("Enter a start date and an end date.");
            else if (form.EndDate < form.StartDate)
                errors.Add("The end date must be the same as or after the start date.");

            OfferImage? image = null;
            if (isImage)
            {
                if (link.Length > OfferOptions.MaxLinkLength || !IsSafeLink(link))
                    errors.Add("The link must start with https://, http:// or / (a page on this website).");

                if (imageFile is { Length: > OfferOptions.MaxImageBytes })
                    errors.Add("The image must be 2 MB or smaller.");
                else if (imageFile is { Length: > 0 })
                {
                    using var buffer = new MemoryStream();
                    await imageFile.CopyToAsync(buffer, ct);
                    var data = buffer.ToArray();
                    if (ImageTypeOf(data) is { } type) image = new OfferImage(data, type);
                    else errors.Add("Upload a PNG, JPG, WebP or GIF image.");
                }
                else if (!hasImage)
                    errors.Add("Choose an image to upload.");
            }
            else if (form.ContentType == OfferOptions.Html)
            {
                if (html.Length is 0 or > OfferOptions.MaxHtmlLength)
                    errors.Add($"The HTML must be 1 to {OfferOptions.MaxHtmlLength:N0} characters.");
                else if (ScriptPattern.IsMatch(html))
                    errors.Add("The HTML can't contain scripts (<script>, onclick and similar, or javascript: links). Use HTML, CSS, images and links.");
            }
            else
                errors.Add("Choose the content type: image or HTML.");

            if (errors.Count > 0) return await FormAsync(form, hasImage, errors, ct);

            var offer = new Offer(
                form.Id, title, placement!.Value, form.Audience!, form.Device!, form.ContentType!,
                isImage && link.Length > 0 ? link : null, isImage ? null : html,
                form.Width!.Value, form.Height!.Value, form.StartDate!.Value, form.EndDate!.Value, form.IsActive, DateTime.UtcNow);
            if (await ClashAsync(offer, ct) is { } clash) return await FormAsync(form, hasImage, [clash], ct);

            var saved = await offers.SaveAsync(offer, existing, image, Actor, ct);

            logger.LogInformation("Admin {Admin} saved offer {OfferId} ({Placement}): {Saved}", Actor, form.Id, placement.Value, saved);
            return saved ? Back("Notice", $"\"{title}\" was saved successfully.") : Back("Error", "That offer could not be found.");
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Offer {OfferId} could not be saved.", form.Id);
            return await FormAsync(form, false, [DatabaseError], ct);
        }
    }

    [HttpPost("toggle/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        try
        {
            if (active && await offers.GetAsync(id, ct) is { } offer && await ClashAsync(offer with { IsActive = true }, ct) is { } clash)
                return Back("Error", clash);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Offer {OfferId} could not be checked.", id);
            return Back("Error", DatabaseError);
        }
        return await ChangeAsync(id, active ? "enabled" : "disabled", o => offers.SetActiveAsync(o, active, Actor, ct), ct);
    }

    [HttpPost("delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Delete(int id, CancellationToken ct) =>
        ChangeAsync(id, "deleted", o => offers.DeleteAsync(o, Actor, ct), ct);

    /// <summary>Who added, edited, enabled, disabled or deleted offers, and when. All offers, or one (?offer=5).</summary>
    [HttpGet("history")]
    public async Task<IActionResult> History(int? offer, int page = 1, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 1, 10_000);
        try
        {
            return View(await offers.HistoryAsync(offer, page, 50, ct));
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "The offer history could not be loaded.");
            return View(new OfferHistoryView([], offer, 1, false,
                "The history could not be loaded. Check that the database is running and that Database\\044_offer_history.sql has been run."));
        }
    }

    /// <summary>An offer's image for the admin pages, whether or not the offer is live.</summary>
    [HttpGet("image/{id:int}")]
    public async Task<IActionResult> Image(int id, CancellationToken ct)
    {
        if (await offers.GetImageAsync(id, ct) is not { } image) return NotFound();
        Response.Headers.CacheControl = "private, no-cache";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Data, image.ContentType);
    }

    /// <summary>The Add / Edit page, with the other bottom ads so the browser can warn before saving.</summary>
    private async Task<IActionResult> FormAsync(OfferForm form, bool hasImage, IReadOnlyList<string> errors, CancellationToken ct)
    {
        IReadOnlyList<Offer> all = [];
        try
        {
            all = await offers.ListAsync(ct);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "The other bottom ads could not be loaded for the offer form.");
        }

        var bottom = all
            .Where(o => o.Id != form.Id && o.Placement == OfferOptions.Bottom && o.IsActive && o.EndDate >= clock.Today)
            .Select(o => new
            {
                title = o.Title, audience = o.Audience, device = o.Device,
                start = o.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                end = o.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            });
        return View("Edit", new OfferEditView(form, hasImage, errors, JsonSerializer.Serialize(bottom)));
    }

    /// <summary>Only one bottom ad at a time: the message when another one would show to the same visitors, or null.</summary>
    private async Task<string?> ClashAsync(Offer offer, CancellationToken ct)
    {
        if ((await offers.ListAsync(ct)).FirstOrDefault(o => offer.ClashesWith(o, clock.Today)) is not { } other) return null;
        return $"Only one bottom ad can show at a time. \"{other.Title}\" already runs from {other.StartDate:dd MMM yyyy} to {other.EndDate:dd MMM yyyy} "
            + "for the same visitors. Disable it first, or choose other dates, another audience or another device.";
    }

    private async Task<IActionResult> ChangeAsync(int id, string what, Func<Offer, Task<bool>> change, CancellationToken ct)
    {
        try
        {
            var changed = await offers.GetAsync(id, ct) is { } offer && await change(offer);
            logger.LogInformation("Admin {Admin}: offer {OfferId} {What}: {Changed}", Actor, id, what, changed);
            return changed ? Back("Notice", $"The offer was {what}.") : Back("Error", "That offer could not be found.");
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Offer {OfferId} could not be {What}.", id, what);
            return Back("Error", DatabaseError);
        }
    }

    private IActionResult Back(string key, string message)
    {
        TempData[key] = message;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Empty, a page on this website (/pricing.html) or an http(s) address.</summary>
    private static bool IsSafeLink(string link) =>
        link.Length == 0
        || (link[0] == '/' && !link.StartsWith("//", StringComparison.Ordinal) && !link.Contains('\\'))
        || (Uri.TryCreate(link, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp));

    /// <summary>The type from the first bytes of the file, not from its name. Null when it is not a supported image.</summary>
    private static string? ImageTypeOf(byte[] d)
    {
        if (d.Length < 12) return null;
        if (d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47) return "image/png";
        if (d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
        if (d[0] == 'G' && d[1] == 'I' && d[2] == 'F' && d[3] == '8') return "image/gif";
        if (d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P') return "image/webp";
        return null;
    }
}
