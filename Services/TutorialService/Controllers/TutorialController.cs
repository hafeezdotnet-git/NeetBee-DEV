using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.TutorialService.Models;
using iTutor.TutorialService.Services;

namespace iTutor.TutorialService.Controllers;

/// <summary>
/// Tutorial content for the signed-in user: Voice Q&amp;A questions, saved listening progress and Azure speech.
/// Every endpoint needs a valid access token. The user is taken from the token, never from the request.
/// </summary>
[ApiController]
[Route("api/tutorial")]
[Authorize]
public sealed class TutorialController(
    IVoiceQuestionService voiceQuestions,
    AzureSpeechService speech,
    ILogger<TutorialController> logger) : ControllerBase
{
    /// <summary>Rows-per-page sizes the Voice Q&amp;A pager offers. Other sizes are rejected.</summary>
    // 500 is used by the web app to load the question catalog in chunks (see QuestionCache).
    private static readonly int[] PageSizes = [5, 10, 20, 50, 500];

    /// <summary>Subjects, voices, and whether Azure speech is configured.</summary>
    [HttpGet("meta")]
    [ProducesResponseType(typeof(TutorialMetaResponse), StatusCodes.Status200OK)]
    public IActionResult Meta() =>
        Ok(new TutorialMetaResponse(voiceQuestions.Subjects, AzureSpeechService.Voices, speech.IsConfigured));

    /// <summary>Exam years that have questions, newest first.</summary>
    [HttpGet("voice-qa/years")]
    [ProducesResponseType(typeof(IReadOnlyList<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Years(CancellationToken cancellationToken) =>
        Ok(await voiceQuestions.GetYearsAsync(cancellationToken));

    /// <summary>One page of questions for the filter. Omit <paramref name="pageSize"/> to get every match.</summary>
    [HttpGet("voice-qa/questions")]
    [ProducesResponseType(typeof(VoiceQuestionsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Questions(
        [FromQuery] string? subject,
        [FromQuery] int? year,
        [FromQuery] int page = 1,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || (pageSize is not null && !PageSizes.Contains(pageSize.Value)))
            return BadRequest();

        try
        {
            var filter = await KnownFilterAsync(subject, year, cancellationToken);
            var (questions, total) = await voiceQuestions.GetPageAsync(filter, page, pageSize, cancellationToken);
            return Ok(new VoiceQuestionsResponse(questions, total));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller went away (page closed or request aborted) while the questions were loading.
            // There is no one left to answer, so this is not an error.
            logger.LogDebug("Voice Q&A request cancelled by the caller");
            return new StatusCodeResult(499);
        }
    }

    /// <summary>Where the user left off for the filter. Returns 204 when nothing has been heard yet.</summary>
    [HttpGet("voice-qa/progress")]
    [ProducesResponseType(typeof(VoiceQaProgressResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetProgress(
        [FromQuery] string? subject, [FromQuery] int? year, CancellationToken cancellationToken)
    {
        if (CurrentUserId is not { } userId) return Unauthorized();

        var filter = await KnownFilterAsync(subject, year, cancellationToken);
        var progress = await voiceQuestions.GetProgressAsync(userId, filter, cancellationToken);
        return progress is { } saved
            ? Ok(new VoiceQaProgressResponse(saved.LastHeardNumber, saved.Total))
            : NoContent();
    }

    /// <summary>Saves the last question the user finished hearing for the filter.</summary>
    [HttpPut("voice-qa/progress")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SaveProgress(
        [FromBody] VoiceQaProgressRequest request, CancellationToken cancellationToken)
    {
        if (CurrentUserId is not { } userId) return Unauthorized();
        if (request.QuestionId <= 0) return BadRequest();

        var filter = await KnownFilterAsync(request.Subject, request.Year, cancellationToken);
        await voiceQuestions.SaveProgressAsync(userId, filter, request.QuestionId, cancellationToken);
        return NoContent();
    }

    /// <summary>Clears the saved progress for the filter, so listening starts from question 1.</summary>
    [HttpDelete("voice-qa/progress")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetProgress(
        [FromQuery] string? subject, [FromQuery] int? year, CancellationToken cancellationToken)
    {
        if (CurrentUserId is not { } userId) return Unauthorized();

        var filter = await KnownFilterAsync(subject, year, cancellationToken);
        await voiceQuestions.ResetProgressAsync(userId, filter, cancellationToken);
        logger.LogInformation("Voice Q&A progress reset for {Scope} by UserId {UserId}", filter.ProgressScope, userId);
        return NoContent();
    }

    /// <summary>Returns MP3 audio for one piece of text in the chosen Azure voice. 503 means Azure is not configured.</summary>
    [HttpPost("speech")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Speak([FromBody] SpeakRequest request, CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > AzureSpeechService.MaxTextLength
            || !AzureSpeechService.IsKnownVoice(request.Voice) || !AzureSpeechService.IsKnownRate(request.Rate))
        {
            return BadRequest();
        }

        if (!speech.IsConfigured) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var audio = await speech.SynthesizeAsync(text, request.Voice!, request.Rate, cancellationToken);
        if (audio is null) return StatusCode(StatusCodes.Status502BadGateway);

        return File(audio, "audio/mpeg");
    }

    /// <summary>The signed-in user's Users.Id, from the sub claim of the access token.</summary>
    private int? CurrentUserId =>
        int.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;

    /// <summary>Accepts only known subjects and years. Anything else means "all".</summary>
    private async Task<VoiceQaFilter> KnownFilterAsync(string? subject, int? year, CancellationToken cancellationToken)
    {
        var knownSubject = voiceQuestions.Subjects
            .FirstOrDefault(s => string.Equals(s, subject, StringComparison.OrdinalIgnoreCase));
        var years = await voiceQuestions.GetYearsAsync(cancellationToken);
        var knownYear = year is not null && years.Contains(year.Value) ? year : null;
        return new VoiceQaFilter(knownSubject, knownYear);
    }
}
