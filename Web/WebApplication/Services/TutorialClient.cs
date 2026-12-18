using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>What the Voice Q&amp;A page needs up front: subjects, voices, and whether Azure speech is configured.</summary>
public sealed record TutorialMeta(IReadOnlyList<string> Subjects, IReadOnlyList<SpeechVoice> Voices, bool SpeechConfigured);

/// <summary>One page of Voice Q&amp;A questions from TutorialService.</summary>
public sealed record VoiceQuestionsPage(IReadOnlyList<VoiceQuestion> Questions, int Total);

/// <summary>A speech result: the audio when it worked, otherwise the status the service returned.</summary>
public sealed record SpeechResult(int StatusCode, byte[]? Audio);

/// <summary>
/// Calls TutorialService through the API Gateway with the signed-in user's access token; the service reads the
/// user from that token. Calls throw <see cref="HttpRequestException"/> when the service is unreachable or fails.
/// </summary>
public sealed class TutorialClient(HttpClient http) : ITutorialClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<TutorialMeta> GetMetaAsync(string accessToken, CancellationToken cancellationToken) =>
        GetJsonAsync<TutorialMeta>("api/tutorial/meta", accessToken, cancellationToken);

    public Task<IReadOnlyList<int>> GetYearsAsync(string accessToken, CancellationToken cancellationToken) =>
        GetJsonAsync<IReadOnlyList<int>>("api/tutorial/voice-qa/years", accessToken, cancellationToken);

    /// <summary>One page of questions. A null <paramref name="pageSize"/> returns every match.</summary>
    public Task<VoiceQuestionsPage> GetQuestionsAsync(
        string accessToken, VoiceQaFilter filter, int page, int? pageSize, CancellationToken cancellationToken)
    {
        var path = "api/tutorial/voice-qa/questions" + Query(
            ("subject", filter.Subject),
            ("year", filter.Year?.ToString(CultureInfo.InvariantCulture)),
            ("page", page.ToString(CultureInfo.InvariantCulture)),
            ("pageSize", pageSize?.ToString(CultureInfo.InvariantCulture)));
        return GetJsonAsync<VoiceQuestionsPage>(path, accessToken, cancellationToken);
    }

    /// <summary>Where the user left off for the filter, or null when nothing has been heard yet.</summary>
    public async Task<(int LastHeardNumber, int Total)?> GetProgressAsync(
        string accessToken, VoiceQaFilter filter, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Get, "api/tutorial/voice-qa/progress" + FilterQuery(filter), accessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent) return null;

        response.EnsureSuccessStatusCode();
        var saved = await response.Content.ReadFromJsonAsync<ProgressResult>(JsonOptions, cancellationToken)
            ?? throw new HttpRequestException("Empty progress response from the tutorial service.");
        return (saved.LastHeardNumber, saved.Total);
    }

    public async Task SaveProgressAsync(string accessToken, VoiceQaFilter filter, int questionId, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Put, "api/tutorial/voice-qa/progress", accessToken);
        request.Content = JsonContent.Create(new { questionId, subject = filter.Subject, year = filter.Year }, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task ResetProgressAsync(string accessToken, VoiceQaFilter filter, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Delete, "api/tutorial/voice-qa/progress" + FilterQuery(filter), accessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Speech for one piece of text. Returns the audio, or the status code the service sent back.</summary>
    public async Task<SpeechResult> SpeakAsync(
        string accessToken, string text, string voice, double rate, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Post, "api/tutorial/speech", accessToken);
        request.Content = JsonContent.Create(new { text, voice, rate }, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken);

        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode) return new SpeechResult(status, null);
        return new SpeechResult(status, await response.Content.ReadAsByteArrayAsync(cancellationToken));
    }

    private async Task<T> GetJsonAsync<T>(string path, string accessToken, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Get, path, accessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            ?? throw new HttpRequestException("Empty response from the tutorial service.");
    }

    private static HttpRequestMessage NewRequest(HttpMethod method, string path, string accessToken)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private static string FilterQuery(VoiceQaFilter filter) => Query(
        ("subject", filter.Subject),
        ("year", filter.Year?.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Builds a query string from the parameters that have a value.</summary>
    private static string Query(params (string Name, string? Value)[] parameters)
    {
        var pairs = parameters
            .Where(p => p.Value is not null)
            .Select(p => Uri.EscapeDataString(p.Name) + "=" + Uri.EscapeDataString(p.Value!));
        var text = string.Join("&", pairs);
        return text.Length == 0 ? "" : "?" + text;
    }

    private sealed record ProgressResult(int LastHeardNumber, int Total);
}
