namespace iTutor.Web.Models;

/// <summary>
/// One page of the Questions &amp; Answers list: questions with their answers, plus the filter and paging numbers.
/// <see cref="AnswersOnly"/> hides the answer options and shows just the correct answer.
/// </summary>
public sealed record QuestionBankPage(
    IReadOnlyList<VoiceQuestion> Questions,
    int Page,
    int PageSize,
    int TotalQuestions,
    VoiceQaFilter Filter,
    IReadOnlyList<string> Subjects,
    IReadOnlyList<int> Years,
    bool AnswersOnly = false,
    string? LoadError = null)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalQuestions / (double)PageSize));
    public int FirstNumber => TotalQuestions == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int LastNumber => Math.Min(Page * PageSize, TotalQuestions);

    /// <summary>Route values for a page link, keeping the filters and the answers-only choice.</summary>
    public Dictionary<string, string> Route(int page)
    {
        var values = Filter.RouteValues(page);
        if (AnswersOnly) values["answersOnly"] = "true";
        return values;
    }
}
