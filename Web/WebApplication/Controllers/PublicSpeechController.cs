using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Read-aloud audio for the public home page (index.html) Voice Q&amp;A, for phones whose browser has no voice of its own
/// (some Android browsers and in-app browsers). Uses Azure AI Speech (Speech:Azure:Key / Region), like the member page.
///   GET  /api/public/speak/status  -> { available, voices }
///   POST /api/public/speak         -> MP3 audio, 503 when Azure Speech is not configured
/// Open to visitors who are not signed in, so it is limited: 600 characters a request, the Indian English voices and
/// the four page speeds only, and 60 requests per visitor (IP address) every 10 minutes.
/// </summary>
[ApiController]
[Route("api/public/speak")]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
public sealed class PublicSpeechController(ITutorialClient tutorial, IMemoryCache cache, ILogger<PublicSpeechController> logger) : ControllerBase
{
    private const int MaxTextLength = 600;
    private const int RequestsPerWindow = 60;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private static readonly double[] Rates = [0.75, 1.0, 1.2, 1.5];

    public sealed record PublicSpeakRequest(string? Text, string? Voice, double Rate);

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct)
    {
        try
        {
            var meta = await tutorial.GetMetaAsync(string.Empty, ct);
            return Ok(new
            {
                available = meta.SpeechConfigured,
                voices = meta.Voices.Where(_ => meta.SpeechConfigured).Select(v => new { id = v.AzureName, name = v.DisplayName }).ToList()
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Public speech status could not be read");
            return Ok(new { available = false, voices = Array.Empty<object>() });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Speak([FromBody] PublicSpeakRequest request, CancellationToken ct)
    {
        var text = (request.Text ?? string.Empty).Trim();
        var voice = request.Voice ?? string.Empty;
        if (text.Length is 0 or > MaxTextLength || !Rates.Any(r => Math.Abs(r - request.Rate) < 0.001))
            return BadRequest();

        // Simple per-visitor limit so the page cannot be used to run up the Azure bill.
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var key = "public-speak:" + ip;
        var count = cache.GetOrCreate(key, e => { e.AbsoluteExpirationRelativeToNow = Window; return new int[1]; })!;
        if (Interlocked.Increment(ref count[0]) > RequestsPerWindow)
        {
            logger.LogWarning("Public speech limit reached for {Ip}", ip);
            return StatusCode(StatusCodes.Status429TooManyRequests);
        }

        try
        {
            var result = await tutorial.SpeakAsync(string.Empty, text, voice, request.Rate, ct);
            if (result.Audio is null)
                return StatusCode(result.StatusCode is StatusCodes.Status400BadRequest ? 400 : StatusCodes.Status503ServiceUnavailable);
            Response.Headers.CacheControl = "public, max-age=86400";
            return File(result.Audio, "audio/mpeg");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Public speech could not reach the speech service");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
