using System.Globalization;

namespace iTutor.TutorialService.Models;

/// <summary>One multiple-choice question for Voice Q&amp;A. <see cref="Number"/> is its position in the filtered list.</summary>
public sealed record VoiceQuestion(
    int Id,
    int Number,
    string Subject,
    int Year,
    string? Topic,
    string Text,
    IReadOnlyList<string> Options,
    int CorrectIndex,
    string Explanation);

/// <summary>Subject and year filters for Voice Q&amp;A (null means "all").</summary>
public sealed record VoiceQaFilter(string? Subject, int? Year)
{
    /// <summary>Key under which listening progress is saved for this filter, e.g. "Biology:2016" or "all:all".</summary>
    public string ProgressScope =>
        $"{Subject ?? "all"}:{(Year is null ? "all" : Year.Value.ToString(CultureInfo.InvariantCulture))}";
}

/// <summary>Body of PUT api/tutorial/voice-qa/progress.</summary>
public sealed class VoiceQaProgressRequest
{
    public int QuestionId { get; set; }
    public string? Subject { get; set; }
    public int? Year { get; set; }
}

/// <summary>
/// A selectable voice. <see cref="AzureName"/> is the Azure AI Speech voice ID;
/// <see cref="BrowserHint"/> is matched against the browser's voice names when Azure is not configured.
/// </summary>
public sealed record SpeechVoice(string AzureName, string DisplayName, string Gender, string BrowserHint);

/// <summary>Body of POST api/tutorial/speech.</summary>
public sealed class SpeakRequest
{
    public string? Text { get; set; }
    public string? Voice { get; set; }
    public double Rate { get; set; } = 1.0;
}

/// <summary>Response of GET api/tutorial/meta: subjects, voices, and whether Azure speech is configured.</summary>
public sealed record TutorialMetaResponse(IReadOnlyList<string> Subjects, IReadOnlyList<SpeechVoice> Voices, bool SpeechConfigured);

/// <summary>Response of GET api/tutorial/voice-qa/questions.</summary>
public sealed record VoiceQuestionsResponse(IReadOnlyList<VoiceQuestion> Questions, int Total);

/// <summary>Response of GET api/tutorial/voice-qa/progress.</summary>
public sealed record VoiceQaProgressResponse(int LastHeardNumber, int Total);
