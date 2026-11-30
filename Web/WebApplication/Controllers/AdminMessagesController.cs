using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin Messages. The inbox lists messages from users with search, filters, export and delete;
/// Sent lists messages sent; Compose sends a message; Thread opens one user message to reply or change its status.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "PermMessages")]
[Route("Admin/Messages")]
public sealed class AdminMessagesController(
    AdminMessageStore messages,
    IHelpDeskTicketStore tickets,
    ILogger<AdminMessagesController> logger,
    IWebHostEnvironment environment) : Controller
{
    private static readonly string[] Audiences = ["Single", "Multiple", "All"];
    private static readonly string[] Ranges = ["", "today", "7d", "30d"];
    private const int PageSize = 5;
    private const int SentPageSize = 5;
    private static readonly string[] AllowedAttachmentExtensions = [".pdf", ".doc", ".docx", ".jpg", ".jpeg", ".png"];
    private const long MaxAttachmentBytes = 10L * 1024 * 1024;
    private const int MaxAttachments = 5;

    /// <summary>The inbox: messages from users, with search, filters and paging.</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(
        [FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? category,
        [FromQuery] string? range, [FromQuery] int page = 1, CancellationToken ct = default)
    {
        ViewData["Title"] = "Messages";
        ViewData["Active"] = "messages";
        ViewData["MsgTab"] = "inbox";

        var all = await tickets.AllAsync(ct);
        var filtered = await FilterTicketsAsync(all, q, status, category, range, ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)PageSize));
        var current = Math.Clamp(page, 1, totalPages);
        var pageTickets = filtered.Skip((current - 1) * PageSize).Take(PageSize).ToList();

        var model = new AdminMessagesViewModel
        {
            Query = (q ?? string.Empty).Trim(),
            Status = AdminMessagesViewModel.TicketStatuses.FirstOrDefault(s => s == status) ?? string.Empty,
            Category = HelpDeskOptions.Categories.FirstOrDefault(c => c == category) ?? string.Empty,
            Range = range is not null && Ranges.Contains(range) ? range : string.Empty,
            Page = current,
            TotalPages = totalPages,
            FilteredCount = filtered.Count,
            TotalTicketCount = all.Count,
            OpenCount = all.Count(t => string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase)),
            InProgressCount = all.Count(t => string.Equals(t.Status, "In Progress", StringComparison.OrdinalIgnoreCase)),
            ClosedCount = all.Count(t => string.Equals(t.Status, "Closed", StringComparison.OrdinalIgnoreCase)),
            Tickets = pageTickets,
            UsersByName = await messages.ByUserNamesAsync(pageTickets.Select(t => t.UserName).ToList(), ct),
            Notice = TempData["Notice"] as string,
            Error = TempData["Error"] as string
        };
        ViewData["InboxCount"] = filtered.Count;
        return View(model);
    }

    /// <summary>Downloads the messages that match the current inbox filters as CSV.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? category,
        [FromQuery] string? range, CancellationToken ct)
    {
        var rows = await FilterTicketsAsync(await tickets.AllAsync(ct), q, status, category, range, ct);
        var csv = new StringBuilder();
        csv.AppendLine("Ticket ID,Subject,User,Category,Status,Last updated (UTC)");
        foreach (var t in rows)
        {
            csv.AppendLine(string.Join(',', new[]
            {
                t.Code, t.Subject, t.UserName, t.Category, t.Status, t.LastUpdatedUtc.ToString("yyyy-MM-dd HH:mm")
            }.Select(Csv)));
        }
        return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "messages.csv");
    }

    /// <summary>Deletes every inbox message ticked in the table.</summary>
    [HttpPost("delete-selected")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSelected(List<Guid>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0)
        {
            TempData["Error"] = "Tick at least one message to delete.";
            return RedirectToAction(nameof(Index));
        }

        var removed = await DeleteTicketsAsync(ids, ct);
        logger.LogInformation("Admin deleted {Count} user messages", removed);
        TempData["Notice"] = $"{removed} message(s) deleted.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Deletes one message (the trash icon or Delete Ticket in the row menu).</summary>
    [HttpPost("delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var removed = await DeleteTicketsAsync([id], ct);
        TempData[removed > 0 ? "Notice" : "Error"] = removed > 0 ? "The message was deleted." : "That message could not be found.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>The Sent Messages tab: message batches sent to users, with filters, stats and paging.</summary>
    [HttpGet("sent")]
    public async Task<IActionResult> Sent(
        [FromQuery] string? q, [FromQuery] string? audience, [FromQuery] string? range,
        [FromQuery] int page = 1, CancellationToken ct = default)
    {
        ViewData["Title"] = "Sent messages";
        ViewData["Active"] = "messages";
        ViewData["MsgTab"] = "sent";

        var audienceKey = audience is "Single" or "Multiple" or "All" ? audience : null;
        var current = Math.Max(1, page);
        var result = await messages.SearchBatchesAsync(q, audienceKey, SinceFor(range), current, SentPageSize, ct);

        var model = new SentMessagesViewModel
        {
            Query = (q ?? string.Empty).Trim(),
            Audience = audienceKey ?? string.Empty,
            Range = range is not null && Ranges.Contains(range) ? range : string.Empty,
            Page = current,
            TotalPages = Math.Max(1, (int)Math.Ceiling(result.Total / (double)SentPageSize)),
            Total = result.Total,
            Items = result.Items,
            Stats = await messages.BatchStatsAsync(ct),
            Notice = TempData["Notice"] as string,
            Error = TempData["Error"] as string
        };
        return View(model);
    }

    /// <summary>Downloads the sent messages that match the current filters as CSV.</summary>
    [HttpGet("sent/export")]
    public async Task<IActionResult> ExportSent(
        [FromQuery] string? q, [FromQuery] string? audience, [FromQuery] string? range, CancellationToken ct)
    {
        var audienceKey = audience is "Single" or "Multiple" or "All" ? audience : null;
        var result = await messages.SearchBatchesAsync(q, audienceKey, SinceFor(range), 1, 5000, ct);

        var csv = new StringBuilder();
        csv.AppendLine("Date (UTC),Sent to,Subject,Recipients,Sent by");
        foreach (var b in result.Items)
        {
            csv.AppendLine(string.Join(',', new[]
            {
                b.CreatedUtc.ToString("yyyy-MM-dd HH:mm"), b.Audience, b.Subject, b.RecipientCount.ToString(), b.SentBy
            }.Select(Csv)));
        }
        return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "sent-messages.csv");
    }

    /// <summary>Deletes sent message batches ticked in the table, or the one row whose trash icon was used.</summary>
    [HttpPost("sent/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSent(List<long>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0)
        {
            TempData["Error"] = "Tick at least one message to delete.";
            return RedirectToAction(nameof(Sent));
        }

        var removed = await messages.DeleteBatchesAsync(ids, ct);
        logger.LogInformation("Admin deleted {Count} sent message batches", removed);
        TempData["Notice"] = $"{removed} sent message(s) deleted.";
        return RedirectToAction(nameof(Sent));
    }

    /// <summary>Opens the compose page with a sent message's subject and body, for sending it again.</summary>
    [HttpPost("sent/duplicate")]
    [ValidateAntiForgeryToken]
    public IActionResult Duplicate(string? subject, string? body)
    {
        TempData["DraftSubject"] = subject ?? string.Empty;
        TempData["DraftBody"] = body ?? string.Empty;
        return RedirectToAction(nameof(Compose));
    }

    /// <summary>The compose page for sending a message.</summary>
    [HttpGet("compose")]
    public async Task<IActionResult> Compose(CancellationToken ct)
    {
        var draft = new AdminMessagesViewModel
        {
            Subject = TempData["DraftSubject"] as string ?? string.Empty,
            Body = TempData["DraftBody"] as string ?? string.Empty
        };
        return View(await BuildComposeAsync(draft, ct));
    }

    [HttpPost("compose/search")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Search(AdminMessagesViewModel model, CancellationToken ct)
    {
        return View("Compose", await BuildComposeAsync(model, ct));
    }

    [HttpPost("compose/add")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(AdminMessagesViewModel model, CancellationToken ct)
    {
        if (model.AddId is int id)
            model.Selected = model.Audience == "Single"
                ? id.ToString()
                : string.Join(",", ParseIds(model.Selected).Append(id).Distinct());
        model.AddId = null;
        return View("Compose", await BuildComposeAsync(model, ct));
    }

    [HttpPost("compose/remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(AdminMessagesViewModel model, CancellationToken ct)
    {
        if (model.RemoveId is int id)
            model.Selected = string.Join(",", ParseIds(model.Selected).Where(x => x != id));
        model.RemoveId = null;
        return View("Compose", await BuildComposeAsync(model, ct));
    }

    [HttpPost("compose/send")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(AdminMessagesViewModel model, CancellationToken ct)
    {
        var subject = (model.Subject ?? string.Empty).Trim();
        var body = (model.Body ?? string.Empty).Trim();
        var audience = model.Audience ?? string.Empty;

        IReadOnlyList<UserMatch> recipients = [];
        string? error = null;
        if (!Audiences.Contains(audience))
            error = "Choose who should receive the message.";
        else if (subject.Length == 0)
            error = "Enter a subject.";
        else if (subject.Length > 150)
            error = "The subject can be at most 150 characters.";
        else if (body.Length == 0)
            error = "Write the message.";
        else if (body.Length > 4000)
            error = "The message can be at most 4000 characters.";
        else
        {
            recipients = audience == "All"
                ? await messages.AllActiveUsersAsync(ct)
                : await messages.UsersByIdsAsync(ParseIds(model.Selected), ct);

            if (audience == "Single" && recipients.Count != 1)
                error = "Choose exactly one user for a single message.";
            else if (audience == "Multiple" && recipients.Count == 0)
                error = "Choose at least one user.";
            else if (recipients.Count == 0)
                error = "There are no active users to send to.";
        }

        var files = (model.Attachments ?? []).Where(f => f.Length > 0).ToList();
        if (error is null && files.Count > MaxAttachments)
            error = $"You can attach up to {MaxAttachments} files.";
        else if (error is null && files.Any(f => !AllowedAttachmentExtensions.Contains(Path.GetExtension(f.FileName).ToLowerInvariant()) || f.Length > MaxAttachmentBytes))
            error = "Each file must be a PDF, DOC, DOCX, JPG or PNG, up to 10 MB.";

        if (error is not null)
        {
            model.Error = error;
            return View("Compose", await BuildComposeAsync(model, ct));
        }

        var sentBy = User.Identity?.Name ?? "Admin";
        var batchId = await messages.SaveBatchAsync(audience, subject, body, sentBy, recipients, ct);
        foreach (var file in files)
            await SaveAttachmentAsync(batchId, file, ct);
        logger.LogInformation("Admin message batch {BatchId} saved for {Count} recipients ({Audience})", batchId, recipients.Count, audience);

        TempData["Notice"] = $"Message saved for {recipients.Count} user(s).";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// One message from a user, with its replies, user details and neighbours for Prev/Next.
    /// Opening an Open message sets it to In Progress.
    /// </summary>
    [HttpGet("thread/{id:guid}")]
    public async Task<IActionResult> Thread(Guid id, CancellationToken ct)
    {
        ViewData["Title"] = "Message";
        ViewData["Active"] = "messages";
        ViewData["MsgTab"] = "inbox";
        ViewData["Notice"] = TempData["Notice"] as string;
        ViewData["Error"] = TempData["Error"] as string;

        var all = await tickets.AllAsync(ct);
        var index = all.ToList().FindIndex(t => t.Id == id);
        if (index < 0)
        {
            TempData["Error"] = "That message could not be found.";
            return RedirectToAction(nameof(Index));
        }

        var ticket = all[index];
        if (string.Equals(ticket.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            ticket = (await tickets.SetStatusAsync(id, "In Progress", ct)) ?? ticket;
            logger.LogInformation("Ticket {TicketId} opened by admin; status set to In Progress", id);
        }

        ViewData["PrevId"] = index > 0 ? all[index - 1].Id : (Guid?)null;
        ViewData["NextId"] = index < all.Count - 1 ? all[index + 1].Id : (Guid?)null;
        var users = await messages.ByUserNamesAsync(new[] { ticket.UserName }, ct);
        ViewData["UserMatch"] = users.TryGetValue(ticket.UserName, out var match) ? match : null;
        return View(ticket);
    }

    /// <summary>
    /// Adds an admin reply and/or changes the status. A reply is needed unless the status changes.
    /// The user name comes from the stored message, not the form.
    /// </summary>
    [HttpPost("reply")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(Guid ticketId, string? replyText, string? status, CancellationToken ct)
    {
        var text = (replyText ?? string.Empty).Trim();
        if (text.Length > 1000)
        {
            TempData["Error"] = "The reply can be at most 1000 characters.";
            return RedirectToAction(nameof(Thread), new { id = ticketId });
        }

        var ticket = (await tickets.AllAsync(ct)).FirstOrDefault(t => t.Id == ticketId);
        if (ticket is null)
        {
            TempData["Error"] = "That message could not be found.";
            return RedirectToAction(nameof(Index));
        }

        var requested = AdminMessagesViewModel.TicketStatuses.FirstOrDefault(s => s == status) ?? ticket.Status;
        var statusChanged = !string.Equals(requested, ticket.Status, StringComparison.OrdinalIgnoreCase);

        if (text.Length == 0 && !statusChanged)
        {
            TempData["Error"] = "Write a reply, or choose a different status.";
            return RedirectToAction(nameof(Thread), new { id = ticketId });
        }

        var notes = new List<string>();
        if (text.Length > 0)
        {
            var reply = new HelpDeskReply(Guid.NewGuid(), "Support", text, DateTime.UtcNow);
            await tickets.AddReplyAsync(ticketId, ticket.UserName, reply, ct);
            notes.Add($"Reply sent for {ticket.Code}.");
        }
        if (statusChanged)
        {
            await tickets.SetStatusAsync(ticketId, requested, ct);
            notes.Add($"Status set to {requested}.");
            logger.LogInformation("Admin set status of ticket {TicketId} to {Status}", ticketId, requested);
        }

        TempData["Notice"] = string.Join(" ", notes);
        return RedirectToAction(nameof(Thread), new { id = ticketId });
    }

    /// <summary>
    /// Matches the ticket ID (HD-code or GUID), the username, or the user's exact email or mobile number,
    /// then applies the status, category and date filters.
    /// </summary>
    private async Task<IReadOnlyList<HelpDeskTicket>> FilterTicketsAsync(
        IReadOnlyList<HelpDeskTicket> all, string? query, string? status, string? category, string? range, CancellationToken ct)
    {
        IEnumerable<HelpDeskTicket> items = all;

        if (!string.IsNullOrWhiteSpace(status))
            items = items.Where(t => string.Equals(t.Status, status, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(category))
            items = items.Where(t => string.Equals(t.Category, category, StringComparison.OrdinalIgnoreCase));

        DateTime? since = range switch
        {
            "today" => DateTime.UtcNow.Date,
            "7d" => DateTime.UtcNow.AddDays(-7),
            "30d" => DateTime.UtcNow.AddDays(-30),
            _ => null
        };
        if (since is DateTime from)
            items = items.Where(t => t.LastUpdatedUtc >= from);

        var text = (query ?? string.Empty).Trim();
        if (text.Length > 0)
        {
            // Email and mobile lookups are exact matches, so only ask the database when the text looks like one.
            var looksLikeContact = text.Contains('@') || text.Count(char.IsDigit) >= 6;
            var userNames = looksLikeContact
                ? (await messages.SearchUsersAsync(text, ct)).Select(u => u.UserName).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            items = items.Where(t =>
                t.Code.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                t.Id.ToString().Contains(text, StringComparison.OrdinalIgnoreCase) ||
                t.UserName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                userNames.Contains(t.UserName));
        }

        return items.OrderByDescending(t => t.LastUpdatedUtc).ToList();
    }

    private async Task<int> DeleteTicketsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var all = await tickets.AllAsync(ct);
        var removed = 0;
        foreach (var id in ids.Distinct())
        {
            var ticket = all.FirstOrDefault(t => t.Id == id);
            if (ticket is not null && await tickets.DeleteAsync(ticket.Id, ticket.UserName, ct))
                removed++;
        }
        return removed;
    }

    private async Task<AdminMessagesViewModel> BuildComposeAsync(AdminMessagesViewModel model, CancellationToken ct)
    {
        ViewData["Title"] = "Send message";
        ViewData["Active"] = "messages";
        ViewData["MsgTab"] = "compose";

        if (string.IsNullOrEmpty(model.Audience) || !Audiences.Contains(model.Audience))
            model.Audience = "Single";

        model.Recipients = await messages.UsersByIdsAsync(ParseIds(model.Selected), ct);
        model.Selected = string.Join(",", model.Recipients.Select(r => r.Id));
        model.Results = string.IsNullOrWhiteSpace(model.Query)
            ? Array.Empty<UserMatch>()
            : await messages.SearchUsersAsync(model.Query, ct);
        model.ActiveUserCount = await messages.ActiveUserCountAsync(ct);
        return model;
    }

    private static DateTime? SinceFor(string? range) => range switch
    {
        "today" => DateTime.UtcNow.Date,
        "7d" => DateTime.UtcNow.AddDays(-7),
        "30d" => DateTime.UtcNow.AddDays(-30),
        _ => null
    };

    /// <summary>Saves one uploaded file under App_Data and records it against the message batch.</summary>
    private async Task SaveAttachmentAsync(long batchId, IFormFile file, CancellationToken ct)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var storedName = $"{Guid.NewGuid():N}{extension}";
        var folder = Path.Combine(environment.ContentRootPath, "App_Data", "message-attachments");
        Directory.CreateDirectory(folder);

        await using (var stream = System.IO.File.Create(Path.Combine(folder, storedName)))
        {
            await file.CopyToAsync(stream, ct);
        }
        await messages.AddAttachmentAsync(batchId, Path.GetFileName(file.FileName), storedName,
            string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
            file.Length, ct);
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private static List<int> ParseIds(string? text) =>
        (text ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var v) ? v : 0)
            .Where(v => v > 0)
            .Distinct()
            .ToList();
}
