using iTutor.TutorialService.Models;
using iTutor.TutorialService.Services;

namespace iTutor.TutorialService;

/// <summary>Registers Voice Q&amp;A and speech. The host also registers the shared cache and question catalog.</summary>
public static class TutorialModule
{
    public static IServiceCollection AddTutorialModule(this IServiceCollection services)
    {
        // Voice Q&A: questions and saved progress from SQL Server (dbo.Questions, "NeetBee" connection string).
        services.AddScoped<IVoiceQuestionService, SqlVoiceQuestionService>();

        // Azure AI Speech (optional; without a key the Voice Q&A page uses browser speech instead).
        services.AddMemoryCache();
        services.AddHttpClient<AzureSpeechService>(client => client.Timeout = TimeSpan.FromSeconds(15));
        return services;
    }

    /// <summary>Accepts only known subjects and years. Anything else means "all".</summary>
    public static async Task<VoiceQaFilter> KnownFilterAsync(
        this IVoiceQuestionService voiceQuestions, string? subject, int? year, CancellationToken cancellationToken)
    {
        var knownSubject = voiceQuestions.Subjects
            .FirstOrDefault(s => string.Equals(s, subject, StringComparison.OrdinalIgnoreCase));
        var years = await voiceQuestions.GetYearsAsync(cancellationToken);
        var knownYear = year is not null && years.Contains(year.Value) ? year : null;
        return new VoiceQaFilter(knownSubject, knownYear);
    }
}
