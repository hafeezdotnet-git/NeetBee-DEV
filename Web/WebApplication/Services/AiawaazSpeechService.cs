using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Text.Json;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Server side integration with Aiawaaz. Its API key is never sent to the browser.</summary>
public interface IAiawaazSpeechService
{
    bool IsConfigured { get; }
    Task<IReadOnlyList<SpeechVoice>> GetEnglishVoicesAsync(CancellationToken cancellationToken);
    Task<SpeechResult> SpeakAsync(string text, string voice, CancellationToken cancellationToken);
}

public sealed class AiawaazSpeechService(HttpClient http, IConfiguration configuration) : IAiawaazSpeechService
{
    private const int MaxTextLength = 5000;
    private string? ApiKey => configuration["Aiawaaz:ApiKey"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public async Task<IReadOnlyList<SpeechVoice>> GetEnglishVoicesAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured) return [];

        using var request = NewRequest(HttpMethod.Get, "api/v1/voices");
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var voices = FindVoiceArray(document.RootElement);
        if (voices is null) return [];

        return voices.Value.EnumerateArray().Select(ParseVoice).Where(v => v is not null)
            .Select(v => v!).Where(IsEnglishVoice).Select(ToSpeechVoice).ToList();
    }

    public async Task<SpeechResult> SpeakAsync(string text, string voice, CancellationToken cancellationToken)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Length > MaxTextLength || string.IsNullOrWhiteSpace(voice))
            return new SpeechResult(StatusCodes.Status400BadRequest, null);
        if (!IsConfigured) return new SpeechResult(StatusCodes.Status503ServiceUnavailable, null);

        using var request = NewRequest(HttpMethod.Post, "api/v1/text-to-speech/" + Uri.EscapeDataString(voice));
        request.Content = JsonContent.Create(new { text, model_id = "v2" });
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return new SpeechResult((int)response.StatusCode, null);
        return new SpeechResult((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(cancellationToken));
    }

    private HttpRequestMessage NewRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-API-Key", ApiKey);
        return request;
    }

    private static JsonElement? FindVoiceArray(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array) return value;
        if (value.ValueKind != JsonValueKind.Object) return null;
        // Voice catalog responses differ between Aiawaaz API revisions. Prefer the
        // conventional collection names, then walk other wrappers (e.g. response.payload).
        foreach (var property in value.EnumerateObject())
            if (property.Value.ValueKind == JsonValueKind.Array
                && (property.Name.Contains("voice", StringComparison.OrdinalIgnoreCase)
                    || property.Name is "data" or "items" or "results")) return property.Value;
        foreach (var property in value.EnumerateObject())
            if (property.Value.ValueKind == JsonValueKind.Object && FindVoiceArray(property.Value) is { } nested) return nested;
        return null;
    }

    private static VoiceCandidate? ParseVoice(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = ReadString(item, "voice_id", "voiceId", "speaker_id", "speakerId", "id", "model_id");
        if (string.IsNullOrWhiteSpace(id)) return null;
        var name = ReadString(item, "name", "display_name", "displayName", "voice_name", "voice") ?? id;
        var gender = ReadString(item, "gender", "sex", "voice_gender", "gender_name") ?? "Voice";
        // Aiawaaz account/API versions expose locale metadata under different property names and
        // sometimes nest it. Search the full voice record so those variants still filter correctly.
        var language = name + " " + item.ToString();
        return new VoiceCandidate(id, name, gender, language);
    }

    private static string? ReadString(JsonElement value, params string[] names)
    {
        foreach (var property in value.EnumerateObject())
        {
            if (!names.Contains(property.Name, StringComparer.OrdinalIgnoreCase)) continue;
            if (property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString();
            if (property.Value.ValueKind == JsonValueKind.Array)
                return string.Join(" ", property.Value.EnumerateArray().Select(x => x.ToString()));
            return property.Value.ToString();
        }
        return null;
    }

    private static bool IsEnglishVoice(VoiceCandidate voice)
    {
        var info = voice.LanguageInfo;
        return info.Contains("english", StringComparison.OrdinalIgnoreCase)
            || info.Contains("en-in", StringComparison.OrdinalIgnoreCase)
            || info.Contains("en_in", StringComparison.OrdinalIgnoreCase)
            // Some catalog records use ISO language codes instead of a language name.
            || Regex.IsMatch(info, "(?<![a-z])(?:en|eng)(?:[-_][a-z]{2})?(?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static SpeechVoice ToSpeechVoice(VoiceCandidate voice)
    {
        var gender = voice.Gender.Equals("male", StringComparison.OrdinalIgnoreCase) ? "Male"
            : voice.Gender.Equals("female", StringComparison.OrdinalIgnoreCase) ? "Female" : null;
        var displayName = gender is null || voice.Name.Contains(gender, StringComparison.OrdinalIgnoreCase)
            ? voice.Name : $"{voice.Name} ({gender})";
        return new SpeechVoice(voice.Id, displayName, voice.Gender, voice.Name);
    }

    private sealed record VoiceCandidate(string Id, string Name, string Gender, string LanguageInfo);
}
