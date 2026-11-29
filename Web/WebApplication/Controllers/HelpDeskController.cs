using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Helpdesk for students: list their own tickets, raise a new ticket with an optional screenshot,
/// and view the screenshot attached to one of their tickets.
/// </summary>
[Authorize]
public sealed class HelpDeskController(ILogger<HelpDeskController> logger, IHelpDeskTicketStore store) : Controller
{
    private const string MessageKey = "HelpDeskMessage";
    private const string ErrorKey = "HelpDeskError";
    private const int TicketsPageSize = 5;

    private string UserKey => User.Identity?.Name ?? string.Empty;

    /// <summary>
    /// The student's tickets, newest first, with search and filters applied on the server and
    /// five tickets per page. The status totals are for all of the student's tickets.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Tickets(string? q = null, string? status = null, string? priority = null,
        string? period = null, int page = 1, CancellationToken cancellationToken = default, [FromServices] AdminMessageStore? adminMessages = null)
    {
        logger.LogInformation("GET HelpDesk/Tickets requested by {UserName}", UserKey);
        var all = await store.ForUserAsync(UserKey, cancellationToken);
        IReadOnlyList<AdminInboxMessage> fromAdmin = adminMessages is null
            ? Array.Empty<AdminInboxMessage>()
            : await adminMessages.ForUserAsync(UserKey, 20, cancellationToken);
        var filtered = ApplyFilters(all, q, status, priority, period);
        var pageCount = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)TicketsPageSize));
        var current = Math.Clamp(page, 1, pageCount);

        return View(new TicketListView
        {
            Items = filtered.Skip((current - 1) * TicketsPageSize).Take(TicketsPageSize).ToList(),
            AdminMessages = fromAdmin,
            FilteredCount = filtered.Count,
            Page = current,
            PageSize = TicketsPageSize,
            Query = q?.Trim() ?? string.Empty,
            Status = status ?? string.Empty,
            Priority = priority ?? string.Empty,
            Period = period ?? string.Empty,
            Total = all.Count,
            Resolved = all.Count(t => t.Status == "Resolved"),
            InProgress = all.Count(t => t.Status == "In Progress"),
            Open = all.Count(t => t.Status == "Open"),
            Message = TempData[MessageKey] as string
        });
    }

    /// <summary>Applies the search box and the status, priority and time filters.</summary>
    private static IReadOnlyList<HelpDeskTicket> ApplyFilters(IReadOnlyList<HelpDeskTicket> all, string? q,
        string? status, string? priority, string? period)
    {
        IEnumerable<HelpDeskTicket> items = all;

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            items = items.Where(t => t.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || t.Subject.Contains(term, StringComparison.OrdinalIgnoreCase)
                || t.Description.Contains(term, StringComparison.OrdinalIgnoreCase)
                || t.Category.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(status))
        {
            items = items.Where(t => string.Equals(t.Status, status, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(priority))
        {
            items = items.Where(t => string.Equals(t.Priority, priority, StringComparison.OrdinalIgnoreCase));
        }

        DateTime? since = period switch
        {
            "today" => DateTime.UtcNow.Date,
            "7" => DateTime.UtcNow.AddDays(-7),
            "30" => DateTime.UtcNow.AddDays(-30),
            _ => null
        };
        if (since is { } from)
        {
            items = items.Where(t => t.CreatedUtc >= from);
        }

        return items.ToList();
    }

    /// <summary>The raise-ticket form.</summary>
    [HttpGet]
    public IActionResult RaiseTicket() => View(new RaiseTicketForm());

    /// <summary>Checks the form and the screenshot, then saves the ticket as Open.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RaiseTicket(RaiseTicketForm form, CancellationToken cancellationToken = default)
    {
        if (!HelpDeskOptions.Categories.Contains(form.Category))
        {
            ModelState.AddModelError(nameof(form.Category), "Choose a category from the list.");
        }

        if (!HelpDeskOptions.Priorities.Contains(form.Priority))
        {
            ModelState.AddModelError(nameof(form.Priority), "Choose a priority from the list.");
        }

        if (form.Image is { Length: > 0 } image)
        {
            var extension = Path.GetExtension(image.FileName).ToLowerInvariant();
            var isImage = image.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
            var isPdf = string.Equals(image.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase);
            if (!HelpDeskOptions.AllowedExtensions.Contains(extension) || !(isImage || isPdf))
            {
                ModelState.AddModelError(nameof(form.Image), "Upload a PNG, JPG, JPEG, GIF or PDF file.");
            }
            else if (image.Length > HelpDeskOptions.MaxImageBytes)
            {
                ModelState.AddModelError(nameof(form.Image), "The file must be 5 MB or smaller.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var id = Guid.NewGuid();
        string? storedFile = null;
        string? originalName = null;
        if (form.Image is { Length: > 0 } uploaded)
        {
            storedFile = await store.SaveAttachmentAsync(uploaded, id, cancellationToken);
            originalName = Path.GetFileName(uploaded.FileName);
        }

        var ticket = new HelpDeskTicket(
            id,
            UserKey,
            form.Subject.Trim(),
            form.Category,
            form.Priority,
            form.Description.Trim(),
            "Open",
            DateTime.UtcNow,
            storedFile,
            originalName);

        await store.AddAsync(ticket, cancellationToken);
        logger.LogInformation("Helpdesk ticket {TicketCode} raised by {UserName}", ticket.Code, UserKey);

        TempData[MessageKey] = $"Ticket {ticket.Code} was raised. Our team will get back to you soon.";
        return RedirectToAction(nameof(Tickets));
    }

    /// <summary>Shows the screenshot on one of the student's own tickets.</summary>
    [HttpGet]
    public async Task<IActionResult> Attachment(Guid id, Guid? reply = null, CancellationToken cancellationToken = default)
    {
        var ticket = await store.FindForUserAsync(id, UserKey, cancellationToken);
        if (ticket is null) return NotFound();

        var storedName = reply is null
            ? ticket.AttachmentFile
            : ticket.AllReplies.FirstOrDefault(r => r.Id == reply)?.AttachmentFile;
        if (storedName is null) return NotFound();

        var path = store.AttachmentPath(storedName);
        if (!System.IO.File.Exists(path)) return NotFound();

        new FileExtensionContentTypeProvider().TryGetContentType(path, out var contentType);
        return PhysicalFile(path, contentType ?? "application/octet-stream");
    }

    /// <summary>One ticket with its screenshot and conversation, for the student who raised it.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var ticket = await store.FindForUserAsync(id, UserKey, cancellationToken);
        if (ticket is null) return NotFound();
        return View(ticket);
    }

    /// <summary>Adds the student's reply, with an optional attachment, to one of their tickets.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(Guid id, string message, IFormFile? attachment, CancellationToken cancellationToken = default)
    {
        var text = (message ?? string.Empty).Trim();
        if (text.Length == 0 || text.Length > 1000)
        {
            TempData[ErrorKey] = "Write a reply of up to 1000 characters.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var replyId = Guid.NewGuid();
        string? storedFile = null;
        string? originalName = null;
        if (attachment is { Length: > 0 })
        {
            var extension = Path.GetExtension(attachment.FileName).ToLowerInvariant();
            var isImage = attachment.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
            var isPdf = string.Equals(attachment.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase);
            if (!HelpDeskOptions.AllowedExtensions.Contains(extension) || !(isImage || isPdf))
            {
                TempData[ErrorKey] = "Attach a PNG, JPG, JPEG, GIF or PDF file.";
                return RedirectToAction(nameof(Details), new { id });
            }

            if (attachment.Length > HelpDeskOptions.MaxImageBytes)
            {
                TempData[ErrorKey] = "The file must be 5 MB or smaller.";
                return RedirectToAction(nameof(Details), new { id });
            }

            storedFile = await store.SaveAttachmentAsync(attachment, replyId, cancellationToken);
            originalName = Path.GetFileName(attachment.FileName);
        }

        var reply = new HelpDeskReply(replyId, "You", text, DateTime.UtcNow, storedFile, originalName);
        var updated = await store.AddReplyAsync(id, UserKey, reply, cancellationToken);
        if (updated is null) return NotFound();

        logger.LogInformation("Reply added to helpdesk ticket {TicketCode} by {UserName}", updated.Code, UserKey);
        TempData[MessageKey] = "Your reply was sent.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Deletes one of the student's tickets, with its screenshot.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var deleted = await store.DeleteAsync(id, UserKey, cancellationToken);
        if (!deleted) return NotFound();

        logger.LogInformation("Helpdesk ticket {TicketId} deleted by {UserName}", id, UserKey);
        TempData[MessageKey] = "The ticket was deleted.";
        return RedirectToAction(nameof(Tickets));
    }
}
