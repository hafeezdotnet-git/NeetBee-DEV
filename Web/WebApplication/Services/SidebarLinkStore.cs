using Microsoft.Data.SqlClient;
using System.Data;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Sidebar links for students and the admin page. Stored in dbo.SidebarLinks.</summary>
public sealed class SidebarLinkStore(IConfiguration configuration, ILogger<SidebarLinkStore> logger)
{
    /// <summary>Used when the table is missing (script 013 not yet run), so student pages keep working.</summary>
    private static readonly SidebarLink[] Defaults =
    [
        new("dashboard", null, "Dashboard", "Index", "dashboard", "Dashboard", "Your progress at a glance", "nb-nav-item", 10),
        new("features", "Learning", "Study", "Features", "sparkle", "Features", "See everything NEETBee offers", "nb-nav-item", 20),
        new("courses", "Learning", "Study", "Courses", "book", "Courses", "Subject-wise lessons", "nb-nav-item", 30),
        new("revision-notes", "Learning", "Study", "RevisionNotes", "clipboard", "Revision Notes", "Review notes lesson wise", "nb-nav-item", 35),
        new("notes", "Learning", "Study", "Notes", "file", "Notes", "Complete notes lesson wise", "nb-nav-item", 36),
        new("previous-year-papers", "Learning", "Study", "PreviousYearPapers", "file", "Previous Year Papers", "Practise past NEET papers", "nb-nav-item", 40),
        new("mcq-practice", "Learning", "Study", "McqPractice", "target", "MCQ Practice", "Quick topic-wise questions", "nb-nav-item", 50),
        new("mock-tests", "Learning", "Study", "MockTests", "clipboard", "Mock Tests", "Full-length timed exams", "nb-nav-item", 60),
        new("performance-test", "Learning", "Study", "PerformanceTest", "trophy", "Performance Test", "Marks by subject and total", "nb-nav-item", 70),
        new("audio-learning", "Learning", "Study", "AudioLearning", "headphones", "Audio Learning", "Listen to lessons on the go", "nb-nav-item", 80),
        new("questions-answers", "Learning", "Study", "QuestionBank", "file", "Questions & Answers", "Browse questions with answers", "nb-nav-item", 90),
        new("voice-qa", "Learning", "Study", "VoiceQa", "headphones", "Voice Q&A", "Questions read aloud to you", "nb-nav-item", 100),
        new("performance", "My Progress", "Study", "Performance", "chart", "Performance", "Scores and weak areas", "nb-nav-item", 110),
        new("saved-questions", "My Progress", "Study", "SavedQuestions", "bookmark", "Saved Questions", "Questions you bookmarked", "nb-nav-item", 120),
        new("achievements", "My Progress", "Study", "Achievements", "trophy", "Achievements", "Badges and milestones", "nb-nav-item", 130),
        new("plans-pricing", "Account", "Study", "Pricing", "crown", "Plans & Pricing", "Upgrade your plan", "nb-nav-item", 140),
        new("settings", "Account", "Study", "Settings", "settings", "Settings", "Profile and preferences", "nb-nav-item", 150),
        new("help-support", "Account", "Study", "HelpSupport", "help", "Help & Support", "FAQs and contact us", "nb-nav-item", 160),
        new("helpdesk", "Account", "HelpDesk", "Tickets", "headset", "Helpdesk", "Raise and track support tickets", "nb-nav-item", 170)
    ];

    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>Every link, enabled or not. Used by the admin page.</summary>
    public async Task<IReadOnlyList<SidebarLink>> GetAllAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder, IsEnabled FROM dbo.SidebarLinks ORDER BY SortOrder, Id;",
            connection);
        return await ReadAsync(command, ct);
    }

    /// <summary>The enabled links students see, grouped in display order. Falls back to the built-in list if the table is unavailable.</summary>
    public async Task<IReadOnlyList<SidebarGroup>> GroupedVisibleAsync(CancellationToken ct)
    {
        IReadOnlyList<SidebarLink> links;
        try
        {
            links = await GetAllAsync(ct);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Sidebar links table unavailable; using the built-in menu. Run 013 and 014 scripts.");
            links = Defaults;
        }

        return links
            .Where(l => l.IsEnabled)
            .GroupBy(l => l.GroupName)
            .Select(g => new SidebarGroup(g.Key, g.ToList()))
            .ToList();
    }

    public async Task<bool> UpdateAsync(string id, string name, string description, string cssClass, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "UPDATE dbo.SidebarLinks SET Name = @Name, Description = @Description, CssClass = @CssClass WHERE Id = @Id;",
            connection);
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 60).Value = name;
        command.Parameters.Add("@Description", SqlDbType.NVarChar, 120).Value = description;
        command.Parameters.Add("@CssClass", SqlDbType.VarChar, 60).Value = cssClass;
        command.Parameters.Add("@Id", SqlDbType.VarChar, 40).Value = id;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    /// <summary>Sets the display order of one link (the Order box on Manage User Links).</summary>
    public async Task<bool> SetSortOrderAsync(string id, int sortOrder, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("UPDATE dbo.SidebarLinks SET SortOrder = @SortOrder WHERE Id = @Id;", connection);
        command.Parameters.Add("@SortOrder", SqlDbType.Int).Value = sortOrder;
        command.Parameters.Add("@Id", SqlDbType.VarChar, 40).Value = id;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> SetEnabledAsync(string id, bool enabled, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("UPDATE dbo.SidebarLinks SET IsEnabled = @IsEnabled WHERE Id = @Id;", connection);
        command.Parameters.Add("@IsEnabled", SqlDbType.Bit).Value = enabled;
        command.Parameters.Add("@Id", SqlDbType.VarChar, 40).Value = id;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct)
    {
        return await DeleteManyAsync([id], ct) > 0;
    }

    public async Task<int> DeleteManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return 0;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("DELETE FROM dbo.SidebarLinks WHERE Id = @Id;", connection);
        var parameter = command.Parameters.Add("@Id", SqlDbType.VarChar, 40);

        var removed = 0;
        foreach (var id in ids)
        {
            parameter.Value = id;
            removed += await command.ExecuteNonQueryAsync(ct);
        }
        return removed;
    }

    private static async Task<IReadOnlyList<SidebarLink>> ReadAsync(SqlCommand command, CancellationToken ct)
    {
        var list = new List<SidebarLink>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new SidebarLink(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetString(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetString(6), reader.GetString(7),
                reader.GetInt32(8), reader.GetBoolean(9)));
        }
        return list;
    }
}
