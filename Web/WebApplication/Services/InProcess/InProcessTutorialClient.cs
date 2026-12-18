using System.Net;
using iTutor.AuthenticationService.Services;
using iTutor.TutorialService;
using iTutor.TutorialService.Services;
using iTutor.Web.Models;
using TutorialModels = iTutor.TutorialService.Models;

namespace iTutor.Web.Services;

/// <summary>Three-tier mode: calls the tutorial business layer directly, with no HTTP.</summary>
public sealed class InProcessTutorialClient(
    IVoiceQuestionService voiceQuestions,
    AzureSpeechService speech,
    IAccessTokenReader tokens) : ITutorialClient
{
    public Task<TutorialMeta> GetMetaAsync(string accessToken, CancellationToken cancellationToken) =>
        Task.FromResult(new TutorialMeta(
            voiceQuestions.Subjects,
            AzureSpeechService.Voices.Select(v => new SpeechVoice(v.AzureName, v.DisplayName, v.Gender, v.BrowserHint)).ToList(),
            speech.IsConfigured));

    public Task<IReadOnlyList<int>> GetYearsAsync(string accessToken, CancellationToken cancellationToken) =>
        RunAsync(() => voiceQuestions.GetYearsAsync(cancellationToken));

    public Task<VoiceQuestionsPage> GetQuestionsAsync(
        string accessToken, VoiceQaFilter filter, int page, int? pageSize, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var (questions, total) = await voiceQuestions.GetPageAsync(
                await KnownAsync(filter, cancellationToken), Math.Max(1, page), pageSize, cancellationToken);
            return new VoiceQuestionsPage(questions.Select(q => new VoiceQuestion(
                q.Id, q.Number, q.Subject, q.Year, q.Topic, q.Text, q.Options, q.CorrectIndex, q.Explanation)).ToList(), total);
        });

    public Task<(int LastHeardNumber, int Total)?> GetProgressAsync(
        string accessToken, VoiceQaFilter filter, CancellationToken cancellationToken) =>
        RunAsync(async () => await voiceQuestions.GetProgressAsync(
            UserId(accessToken), await KnownAsync(filter, cancellationToken), cancellationToken));

    public Task SaveProgressAsync(string accessToken, VoiceQaFilter filter, int questionId, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            if (questionId <= 0) throw new HttpRequestException("The question is not valid.", null, HttpStatusCode.BadRequest);
            await voiceQuestions.SaveProgressAsync(
                UserId(accessToken), await KnownAsync(filter, cancellationToken), questionId, cancellationToken);
            return true;
        });

    public Task ResetProgressAsync(string accessToken, VoiceQaFilter filter, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            await voiceQuestions.ResetProgressAsync(UserId(accessToken), await KnownAsync(filter, cancellationToken), cancellationToken);
            return true;
        });

    public async Task<SpeechResult> SpeakAsync(
        string accessToken, string text, string voice, double rate, CancellationToken cancellationToken)
    {
        var content = text.Trim();
        if (content.Length == 0 || content.Length > AzureSpeechService.MaxTextLength
            || !AzureSpeechService.IsKnownVoice(voice) || !AzureSpeechService.IsKnownRate(rate))
            return new SpeechResult(StatusCodes.Status400BadRequest, null);
        if (!speech.IsConfigured)
            return new SpeechResult(StatusCodes.Status503ServiceUnavailable, null);

        var audio = await speech.SynthesizeAsync(content, voice, rate, cancellationToken);
        return new SpeechResult(audio is null ? StatusCodes.Status502BadGateway : StatusCodes.Status200OK, audio);
    }

    private Task<TutorialModels.VoiceQaFilter> KnownAsync(VoiceQaFilter filter, CancellationToken cancellationToken) =>
        voiceQuestions.KnownFilterAsync(filter.Subject, filter.Year, cancellationToken);

    private int UserId(string accessToken) => tokens.Read(accessToken)?.Id
        ?? throw new HttpRequestException("The access token is not valid.", null, HttpStatusCode.Unauthorized);

    /// <summary>The pages handle HttpRequestException, so a data error is reported as one.</summary>
    private static async Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or HttpRequestException))
        {
            throw new HttpRequestException("Tutorial data could not be read.", ex);
        }
    }
}
