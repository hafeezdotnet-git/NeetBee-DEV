using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>The offers js/offers.js shows on the website: today's, for a visitor or for a signed-in member.</summary>
[AllowAnonymous]
[Route("Offers")]
public sealed class OffersController(OfferStore offers, PlannerClock clock) : Controller
{
    [HttpGet("Active")]
    public async Task<IActionResult> Active(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var live = await offers.LiveAsync(clock.Today, User.Identity?.IsAuthenticated == true, ct);
        return Json(live.Select(o => new
        {
            id = o.Id,
            title = o.Title,
            placement = o.Placement,
            device = o.Device,
            width = o.Width,
            height = o.Height,
            version = o.UpdatedUtc.Ticks.ToString(),
            image = o.ContentType == OfferOptions.Image ? $"/Offers/Image/{o.Id}?v={o.UpdatedUtc.Ticks}" : null,
            link = o.LinkUrl,
            html = o.HtmlContent
        }));
    }

    /// <summary>The image of an offer that is live today.</summary>
    [HttpGet("Image/{id:int}")]
    public async Task<IActionResult> Image(int id, CancellationToken ct)
    {
        try
        {
            if (await offers.GetAsync(id, ct) is not { } offer || !offer.IsLiveOn(clock.Today)) return NotFound();
            if (await offers.GetImageAsync(id, ct) is not { } image) return NotFound();

            // The address changes whenever the offer is saved, so the browser can keep the image.
            Response.Headers.CacheControl = "public, max-age=604800";
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(image.Data, image.ContentType);
        }
        catch (SqlException)
        {
            return NotFound();
        }
    }
}
