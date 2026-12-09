"""Adds the Redis cache and start-up loading of questions and configuration. Safe to re-run.
Run from the repository root:  python tools/apply_redis_cache_edits.py"""
import io, os, re, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))


def patch(rel, marker, replacements):
    path = os.path.join(ROOT, rel)
    raw = open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig")
    nl = "\r\n" if "\r\n" in text else "\n"
    if marker in text:
        print("already done:", rel)
        return
    for old, new in replacements:
        if callable(old):
            text = old(text, nl)
            continue
        old, new = old.replace("\n", nl), new.replace("\n", nl)
        if old not in text:
            sys.exit("ANCHOR NOT FOUND in %s:\n%s" % (rel, old))
        text = text.replace(old, new)
    with io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="") as f:
        f.write(text)
    print("edited:", rel)


def replace_between(start, end, new):
    """Replaces the text from `start` (inclusive) up to `end` (exclusive)."""
    def run(text, nl):
        s, e = start.replace("\n", nl), end.replace("\n", nl)
        i = text.find(s)
        j = text.find(e, i)
        if i < 0 or j < 0:
            sys.exit("BLOCK NOT FOUND: %r .. %r" % (start, end))
        return text[:i] + new.replace("\n", nl) + text[j:]
    return run


# =============================================================== Common: Redis + SQL packages
patch("Common/NeetBee.Common/iTutor.Common.csproj", "StackExchange.Redis", [(
    '    <PackageReference Include="Serilog.Sinks.File" Version="6.0.0" />\n',
    '    <PackageReference Include="Serilog.Sinks.File" Version="6.0.0" />\n'
    '    <!-- Caching: Redis (Caching/NeetBeeCache.cs) and the shared question bank read from SQL Server (Questions/QuestionCatalog.cs). -->\n'
    '    <PackageReference Include="StackExchange.Redis" Version="2.8.16" />\n'
    '    <PackageReference Include="Microsoft.Data.SqlClient" Version="5.1.6" />\n')])

# =============================================================== TutorialService (API)
patch("Services/TutorialService/Program.cs", "AddNeetBeeCache", [
    ("using iTutor.Common.Logging;", "using iTutor.Common.Caching;\nusing iTutor.Common.Logging;"),
    ("builder.Services.AddScoped<IVoiceQuestionService, SqlVoiceQuestionService>();",
     "builder.Services.AddScoped<IVoiceQuestionService, SqlVoiceQuestionService>();\n\n"
     "// ---- Redis cache (\"Redis\" section) with the question bank loaded when the service starts ----\n"
     "builder.Services.AddNeetBeeCache(builder.Configuration);\n"
     "builder.Services.AddQuestionCatalog();"),
])

patch("Services/TutorialService/Services/VoiceQuestionService.cs", "QuestionCatalogProvider", [
    ("using Microsoft.Data.SqlClient;", "using Microsoft.Data.SqlClient;\nusing iTutor.Common.Questions;"),
    ("public sealed class SqlVoiceQuestionService(IConfiguration configuration, ILogger<SqlVoiceQuestionService> logger)",
     "public sealed class SqlVoiceQuestionService(IConfiguration configuration, QuestionCatalogProvider catalog, ILogger<SqlVoiceQuestionService> logger)"),
    (replace_between("    public async Task<IReadOnlyList<int>> GetYearsAsync(CancellationToken cancellationToken)",
                     "    public async Task<(int LastHeardNumber, int Total)?> GetProgressAsync(",
'''    /// <summary>Exam years, newest first (at most ten), from the cached question bank.</summary>
    public async Task<IReadOnlyList<int>> GetYearsAsync(CancellationToken cancellationToken) =>
        (await catalog.GetAsync(cancellationToken)).Years;

    /// <summary>
    /// One page of questions from the cached question bank (Redis, loaded from dbo.Questions when the service starts),
    /// in the same order as before: newest exam year first, then source row.
    /// </summary>
    public async Task<(IReadOnlyList<VoiceQuestion> Questions, int Total)> GetPageAsync(
        VoiceQaFilter filter, int page, int? pageSize, CancellationToken cancellationToken)
    {
        var bank = await catalog.GetAsync(cancellationToken);
        var matches = bank.Filter(filter.Subject, filter.Year).ToList();

        var skip = pageSize is null ? 0 : Math.Max(0, (page - 1) * pageSize.Value);
        var take = pageSize ?? matches.Count;
        var questions = matches.Skip(skip).Take(take)
            .Select((q, i) => new VoiceQuestion(
                Id: q.Id,
                Number: skip + i + 1,
                Subject: q.Subject,
                Year: q.ExamYear,
                Topic: q.Topic,
                Text: q.Text,
                Options: q.Options,
                CorrectIndex: q.CorrectIndex,
                Explanation: q.Explanation))
            .ToList();

        logger.LogDebug("Voice Q&A page {Subject}/{Year}: {Count} of {Total} (from cache)", filter.Subject, filter.Year, questions.Count, matches.Count);
        return (questions, matches.Count);
    }

'''), None),
])

patch("Services/TutorialService/appsettings.json", '"Redis"', [(
    '  "ConnectionStrings": {',
    '  "Redis": {\n    "ConnectionString": "localhost:6379",\n    "InstanceName": "neetbee:",\n    "LocalCacheSeconds": 30\n  },\n  "ConnectionStrings": {')])


# =============================================================== Web application
patch("Web/WebApplication/iTutor.WebApplication.csproj", "NeetBee.Common", [(
    "</Project>",
    "  <ItemGroup>\n"
    "    <!-- Shared Redis cache and question bank (Common/NeetBee.Common). -->\n"
    "    <ProjectReference Include=\"..\\..\\Common\\NeetBee.Common\\iTutor.Common.csproj\" />\n"
    "  </ItemGroup>\n\n"
    "</Project>")])

patch("Web/WebApplication/Dockerfile", "NeetBee.Common", [(
    'COPY ["Web/WebApplication/iTutor.WebApplication.csproj", "Web/WebApplication/"]',
    'COPY ["Web/WebApplication/iTutor.WebApplication.csproj", "Web/WebApplication/"]\n'
    'COPY ["Common/NeetBee.Common/iTutor.Common.csproj", "Common/NeetBee.Common/"]')])

patch("Web/WebApplication/Program.cs", "AddNeetBeeCache", [(
    "builder.Services.AddSingleton<iTutor.Web.Services.QuestionCache>();",
    "builder.Services.AddSingleton<iTutor.Web.Services.QuestionCache>();\n\n"
    "// Redis cache (\"Redis\" section; memory and SQL are used when Redis is down). When the app starts it loads the\n"
    "// question bank and the configuration tables (sidebar, payment plans, provider settings, templates, syllabus).\n"
    "iTutor.Common.Caching.CachingServiceCollectionExtensions.AddNeetBeeCache(builder.Services, builder.Configuration);\n"
    "iTutor.Common.Caching.CachingServiceCollectionExtensions.AddQuestionCatalog(builder.Services);\n"
    "builder.Services.AddSingleton<iTutor.Common.Caching.ICacheWarmer>(sp => sp.GetRequiredService<iTutor.Web.Services.QuestionCache>());\n"
    "iTutor.Common.Caching.CachingServiceCollectionExtensions.AddCacheWarmer<iTutor.Web.Services.SettingsCacheWarmer>(builder.Services);")])

patch("Web/WebApplication/appsettings.json", '"Redis"', [(
    '  "ConnectionStrings": {',
    '  "Redis": {\n    "ConnectionString": "localhost:6379",\n    "InstanceName": "neetbee:",\n    "LocalCacheSeconds": 30\n  },\n  "ConnectionStrings": {')])

# ---- settings stores: read through the cache, clear it on every save
CACHE = "iTutor.Common.Caching.INeetBeeCache cache"

patch("Web/WebApplication/Services/SidebarLinkStore.cs", "WebCacheKeys.SidebarLinks", [
    ("public sealed class SidebarLinkStore(IConfiguration configuration, ILogger<SidebarLinkStore> logger)",
     "public sealed class SidebarLinkStore(IConfiguration configuration, %s, ILogger<SidebarLinkStore> logger)" % CACHE),
    ("    /// <summary>Every link, enabled or not. Used by the admin page.</summary>\n"
     "    public async Task<IReadOnlyList<SidebarLink>> GetAllAsync(CancellationToken ct)\n",
     "    /// <summary>Every link, enabled or not (cached; cleared whenever a link is changed).</summary>\n"
     "    public Task<IReadOnlyList<SidebarLink>> GetAllAsync(CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<IReadOnlyList<SidebarLink>>(WebCacheKeys.SidebarLinks, LoadAllAsync, WebCacheKeys.SettingsLifetime, ct);\n\n"
     "    private async Task<IReadOnlyList<SidebarLink>> LoadAllAsync(CancellationToken ct)\n"),
    ("        return await command.ExecuteNonQueryAsync(ct) > 0;\n",
     "        var changed = await command.ExecuteNonQueryAsync(ct) > 0;\n"
     "        await cache.RemoveAsync(WebCacheKeys.SidebarLinks, ct);\n"
     "        return changed;\n"),
    ("        return removed;\n",
     "        await cache.RemoveAsync(WebCacheKeys.SidebarLinks, ct);\n"
     "        return removed;\n"),
])

patch("Web/WebApplication/Services/PaymentPlanStore.cs", "WebCacheKeys.PaymentPlans", [
    ("public sealed class PaymentPlanStore(IConfiguration configuration)",
     "public sealed class PaymentPlanStore(IConfiguration configuration, %s)" % CACHE),
    ("    /// <summary>Every plan in display order.</summary>\n"
     "    public async Task<IReadOnlyList<PaymentPlanRow>> ListAsync(CancellationToken ct)\n",
     "    /// <summary>Every plan in display order (cached; cleared whenever a plan is saved).</summary>\n"
     "    public Task<IReadOnlyList<PaymentPlanRow>> ListAsync(CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<IReadOnlyList<PaymentPlanRow>>(WebCacheKeys.PaymentPlans, LoadAllAsync, WebCacheKeys.SettingsLifetime, ct);\n\n"
     "    private async Task<IReadOnlyList<PaymentPlanRow>> LoadAllAsync(CancellationToken ct)\n"),
    (replace_between("    /// <summary>One plan by key, or null when it does not exist.</summary>",
                     "    /// <summary>Updates the editable fields of one plan.",
'''    /// <summary>One plan by key, or null when it does not exist (from the cached list).</summary>
    public async Task<PaymentPlanRow?> GetAsync(string key, CancellationToken ct) =>
        (await ListAsync(ct)).FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

'''), None),
    ("        await transaction.CommitAsync(ct);\n        return changed > 0;\n",
     "        await transaction.CommitAsync(ct);\n        await cache.RemoveAsync(WebCacheKeys.PaymentPlans, ct);\n        return changed > 0;\n"),
])

patch("Web/WebApplication/Services/ProviderSettingsStore.cs", "WebCacheKeys.EmailProvider", [
    ("public sealed class ProviderSettingsStore(IConfiguration configuration)",
     "public sealed class ProviderSettingsStore(IConfiguration configuration, %s)" % CACHE),
    ("    public async Task<EmailProviderSettings?> GetEmailAsync(CancellationToken ct)\n",
     "    /// <summary>Email settings without the password (cached; cleared whenever they are saved).</summary>\n"
     "    public Task<EmailProviderSettings?> GetEmailAsync(CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<EmailProviderSettings?>(WebCacheKeys.EmailProvider, LoadEmailAsync, WebCacheKeys.SettingsLifetime, ct);\n\n"
     "    private async Task<EmailProviderSettings?> LoadEmailAsync(CancellationToken ct)\n"),
    ("    public async Task<MessagingProviderSettings?> GetMessagingAsync(CancellationToken ct)\n",
     "    /// <summary>SMS / WhatsApp settings without the auth token (cached; cleared whenever they are saved).</summary>\n"
     "    public Task<MessagingProviderSettings?> GetMessagingAsync(CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<MessagingProviderSettings?>(WebCacheKeys.MessagingProvider, LoadMessagingAsync, WebCacheKeys.SettingsLifetime, ct);\n\n"
     "    private async Task<MessagingProviderSettings?> LoadMessagingAsync(CancellationToken ct)\n"),
    ("        await command.ExecuteNonQueryAsync(ct);\n    }\n",
     "        await command.ExecuteNonQueryAsync(ct);\n        await ForgetAsync(ct);\n    }\n"),
    ("        return await command.ExecuteNonQueryAsync(ct) > 0;\n",
     "        var changed = await command.ExecuteNonQueryAsync(ct) > 0;\n        await ForgetAsync(ct);\n        return changed;\n"),
    (lambda text, nl: text[:text.rstrip().rfind("}")].rstrip() + nl + nl +
        "    /// <summary>Clears the cached provider settings after a save.</summary>" + nl +
        "    private async Task ForgetAsync(CancellationToken ct)" + nl +
        "    {" + nl +
        "        await cache.RemoveAsync(WebCacheKeys.EmailProvider, ct);" + nl +
        "        await cache.RemoveAsync(WebCacheKeys.MessagingProvider, ct);" + nl +
        "    }" + nl + "}" + nl, None),
])

patch("Web/WebApplication/Services/EmailTemplateStore.cs", "WebCacheKeys.EmailTemplates", [
    ("public sealed class EmailTemplateStore(IConfiguration configuration)",
     "public sealed class EmailTemplateStore(IConfiguration configuration, %s)" % CACHE),
    ("    /// <summary>Every template, most recently changed first.</summary>\n"
     "    public async Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct)\n",
     "    /// <summary>Every template, most recently changed first (cached; cleared whenever a template changes).</summary>\n"
     "    public Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<IReadOnlyList<EmailTemplateRow>>(WebCacheKeys.EmailTemplates, LoadAllAsync, WebCacheKeys.SettingsLifetime, ct);\n\n"
     "    private async Task<IReadOnlyList<EmailTemplateRow>> LoadAllAsync(CancellationToken ct)\n"),
    ("    /// <summary>One template with its HTML and SMS text, or null when it does not exist.</summary>\n"
     "    public async Task<EmailTemplateDetail?> GetAsync(int id, CancellationToken ct)\n",
     "    /// <summary>One template with its HTML and SMS text, or null when it does not exist (cached).</summary>\n"
     "    public Task<EmailTemplateDetail?> GetAsync(int id, CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<EmailTemplateDetail?>(WebCacheKeys.EmailTemplate(id), c => LoadOneAsync(id, c), WebCacheKeys.SettingsLifetime, ct);\n\n"
     "    private async Task<EmailTemplateDetail?> LoadOneAsync(int id, CancellationToken ct)\n"),
    ("        return await command.ExecuteNonQueryAsync(ct) > 0;\n",
     "        var changed = await command.ExecuteNonQueryAsync(ct) > 0;\n        await ForgetAsync(id, ct);\n        return changed;\n"),
    ("        return (int)(await command.ExecuteScalarAsync(ct))!;\n",
     "        var newId = (int)(await command.ExecuteScalarAsync(ct))!;\n        await ForgetAsync(newId, ct);\n        return newId;\n"),
    (lambda text, nl: text[:text.rstrip().rfind("}")].rstrip() + nl + nl +
        "    /// <summary>Clears the cached template list and the one template after a change.</summary>" + nl +
        "    private async Task ForgetAsync(int id, CancellationToken ct)" + nl +
        "    {" + nl +
        "        await cache.RemoveAsync(WebCacheKeys.EmailTemplates, ct);" + nl +
        "        await cache.RemoveAsync(WebCacheKeys.EmailTemplate(id), ct);" + nl +
        "    }" + nl + "}" + nl, None),
])

patch("Web/WebApplication/Services/Planner/PlannerRepository.cs", "WebCacheKeys.SyllabusChapters", [
    ("public sealed class PlannerRepository(IConfiguration configuration)",
     "public sealed class PlannerRepository(IConfiguration configuration, %s)" % CACHE),
    ("    /// <summary>Enabled catalogue chapters with their Question Bank question counts.</summary>\n"
     "    public async Task<IReadOnlyList<SyllabusChapter>> GetCatalogueAsync(CancellationToken ct)\n",
     "    /// <summary>Enabled catalogue chapters with their Question Bank question counts (cached).</summary>\n"
     "    public Task<IReadOnlyList<SyllabusChapter>> GetCatalogueAsync(CancellationToken ct) =>\n"
     "        cache.GetOrCreateAsync<IReadOnlyList<SyllabusChapter>>(WebCacheKeys.SyllabusChapters, LoadCatalogueAsync, WebCacheKeys.SyllabusLifetime, ct);\n\n"
     "    private async Task<IReadOnlyList<SyllabusChapter>> LoadCatalogueAsync(CancellationToken ct)\n"),
])

# =============================================================== Docker: a Redis container for development
patch("compose.yaml", "neetbee-redis", [
    ("  notification:\n",
     "  # REDIS: shared cache for configuration and the question bank (Redis__ConnectionString below).\n"
     "  neetbee-redis:\n"
     "    image: redis:7-alpine\n"
     "    container_name: neetbee-redis\n"
     "    command: [\"redis-server\", \"--save\", \"\", \"--appendonly\", \"no\", \"--maxmemory\", \"256mb\", \"--maxmemory-policy\", \"allkeys-lru\"]\n"
     "    ports:\n"
     "      - \"6379:6379\"\n"
     "    networks:\n"
     "      - neetbee-network\n"
     "    restart: unless-stopped\n\n"
     "  notification:\n"),
    ("      Speech__Azure__Region: ${SPEECH_AZURE_REGION:-}\n    depends_on:\n      - neetbee-sqlserver\n",
     "      Speech__Azure__Region: ${SPEECH_AZURE_REGION:-}\n"
     "      Redis__ConnectionString: ${REDIS_CONNECTION_STRING:-neetbee-redis:6379}\n"
     "    depends_on:\n      - neetbee-sqlserver\n      - neetbee-redis\n"),
    ("      Gateway__BaseUrl: http://gateway:8080\n",
     "      Gateway__BaseUrl: http://gateway:8080\n"
     "      Redis__ConnectionString: ${REDIS_CONNECTION_STRING:-neetbee-redis:6379}\n"),
    ("      - gateway\n      - neetbee-sqlserver\n",
     "      - gateway\n      - neetbee-sqlserver\n      - neetbee-redis\n"),
])

print("done")
