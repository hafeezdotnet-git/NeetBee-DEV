using System.Net;
using iTutor.Web.Filters;
using iTutor.Web.Models;
using iTutor.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace iTutor.Web.Tests;

public sealed class WebRulesTests
{
    private static QuestionCache.Catalog Catalog()
    {
        var questions = Enumerable.Range(1, 12)
            .Select(i => new VoiceQuestion(i, i, "Physics", i <= 4 ? 2024 : 2023, null, $"Q{i}", ["a", "b", "c", "d"], 0, ""))
            .Append(new VoiceQuestion(13, 1, "Biology", 2024, null, "Q13", ["a", "b", "c", "d"], 1, ""))
            .ToList();
        return new QuestionCache.Catalog(["Physics", "Biology"], [2024, 2023], questions);
    }

    [Fact]
    public void Question_page_number_is_clamped_to_the_last_page()
    {
        var (items, total, shown) = QuestionCache.Page(Catalog(), new VoiceQaFilter("physics", null, false, 5), page: 99);

        Assert.Equal(12, total);
        Assert.Equal(3, shown);
        Assert.Equal(new[] { 11, 12 }, items.Select(q => q.Id).ToArray());
    }

    [Fact]
    public void Questions_filter_by_year_across_subjects() =>
        Assert.Equal(5, QuestionCache.Filter(Catalog(), new VoiceQaFilter(null, 2024, false)).Count);

    [Fact]
    public void Admin_password_hash_round_trips()
    {
        var stored = AdminPasswordHasher.Hash("Example-1");

        Assert.True(AdminPasswordHasher.Verify("Example-1", stored));
        Assert.False(AdminPasswordHasher.Verify("Example-2", stored));
        Assert.False(AdminPasswordHasher.Verify("Example-1", null));
        Assert.False(AdminPasswordHasher.Verify("Example-1", "not-a-hash"));
    }

    [Fact]
    public void Planner_uses_the_indian_calendar_date()
    {
        var clock = new PlannerClock(new ConfigurationBuilder().Build(), NullLogger<PlannerClock>.Instance);

        Assert.Equal(new DateOnly(2027, 1, 1), clock.ToLocalDate(new DateTime(2027, 1, 1, 18, 29, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2027, 1, 2), clock.ToLocalDate(new DateTime(2027, 1, 1, 18, 30, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2027, 1, 4), PlannerClock.WeekStart(new DateOnly(2027, 1, 10)));
    }

    [Theory]
    [InlineData("/Admin/Login", "203.0.113.9", true)]
    [InlineData("/Admin/Login", "198.51.100.1", false)]
    [InlineData("/Dashboard", "198.51.100.1", true)]
    public async Task Admin_pages_honour_the_ip_allow_list(string path, string address, bool allowed)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AdminAccess:AllowedIpRanges:0"] = "203.0.113.0/24" })
            .Build();
        var reached = false;
        var middleware = new AdminIpRestrictionMiddleware(
            _ => { reached = true; return Task.CompletedTask; }, configuration, NullLogger<AdminIpRestrictionMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);

        await middleware.InvokeAsync(context);

        Assert.Equal(allowed, reached);
        Assert.Equal(allowed ? StatusCodes.Status200OK : StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }
}
