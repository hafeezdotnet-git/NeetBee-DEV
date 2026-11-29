using System.Text.Json;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Keeps helpdesk tickets and their screenshots for each student.</summary>
public interface IHelpDeskTicketStore
{
    Task<IReadOnlyList<HelpDeskTicket>> ForUserAsync(string userName, CancellationToken cancellationToken = default);
    Task<HelpDeskTicket?> FindForUserAsync(Guid id, string userName, CancellationToken cancellationToken = default);
    Task AddAsync(HelpDeskTicket ticket, CancellationToken cancellationToken = default);
    Task<string> SaveAttachmentAsync(IFormFile file, Guid ticketId, CancellationToken cancellationToken = default);
    string AttachmentPath(string storedName);
    Task<HelpDeskTicket?> AddReplyAsync(Guid id, string userName, HelpDeskReply reply, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, string userName, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HelpDeskTicket>> AllAsync(CancellationToken cancellationToken = default);
    Task<HelpDeskTicket?> SetStatusAsync(Guid id, string status, CancellationToken cancellationToken = default);
}

/// <summary>
/// Stores tickets in App_Data/helpdesk/tickets.json and screenshots in App_Data/helpdesk/attachments.
/// Files are kept outside wwwroot so they are only served through the owner-checked Attachment action.
/// </summary>
public sealed class HelpDeskTicketStore : IHelpDeskTicketStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _ticketsFile;
    private readonly string _attachmentDir;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public HelpDeskTicketStore(IWebHostEnvironment environment)
    {
        var dataDir = Path.Combine(environment.ContentRootPath, "App_Data", "helpdesk");
        _ticketsFile = Path.Combine(dataDir, "tickets.json");
        _attachmentDir = Path.Combine(dataDir, "attachments");
        Directory.CreateDirectory(_attachmentDir);
    }

    public async Task<IReadOnlyList<HelpDeskTicket>> ForUserAsync(string userName, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            return tickets
                .Where(t => string.Equals(t.UserName, userName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.CreatedUtc)
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<HelpDeskTicket?> FindForUserAsync(Guid id, string userName, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            return tickets.FirstOrDefault(t => t.Id == id
                && string.Equals(t.UserName, userName, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task AddAsync(HelpDeskTicket ticket, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            tickets.Add(ticket);
            await WriteAllAsync(tickets, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<string> SaveAttachmentAsync(IFormFile file, Guid ticketId, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var storedName = $"{ticketId:N}{extension}";
        await using var target = File.Create(Path.Combine(_attachmentDir, storedName));
        await file.CopyToAsync(target, cancellationToken);
        return storedName;
    }

    public string AttachmentPath(string storedName) => Path.Combine(_attachmentDir, Path.GetFileName(storedName));

    public async Task<HelpDeskTicket?> AddReplyAsync(Guid id, string userName, HelpDeskReply reply, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            var index = tickets.FindIndex(t => t.Id == id && SameUser(t.UserName, userName));
            if (index < 0) return null;

            var updated = tickets[index] with { Replies = [.. tickets[index].AllReplies, reply] };
            tickets[index] = updated;
            await WriteAllAsync(tickets, cancellationToken);
            return updated;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Changes a ticket's status (Open, In Progress, Closed). Used by the admin Messages page.</summary>
    public async Task<HelpDeskTicket?> SetStatusAsync(Guid id, string status, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            var index = tickets.FindIndex(t => t.Id == id);
            if (index < 0) return null;

            tickets[index] = tickets[index] with { Status = status };
            await WriteAllAsync(tickets, cancellationToken);
            return tickets[index];
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Every student's tickets, newest activity first. Used by the admin Messages page.</summary>
    public async Task<IReadOnlyList<HelpDeskTicket>> AllAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            return tickets.OrderByDescending(t => t.LastUpdatedUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> DeleteAsync(Guid id, string userName, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var tickets = await ReadAllAsync(cancellationToken);
            var ticket = tickets.FirstOrDefault(t => t.Id == id && SameUser(t.UserName, userName));
            if (ticket is null) return false;

            foreach (var reply in ticket.AllReplies.Where(r => r.AttachmentFile is not null))
            {
                TryDeleteFile(reply.AttachmentFile!);
            }

            tickets.Remove(ticket);
            await WriteAllAsync(tickets, cancellationToken);

            if (ticket.AttachmentFile is not null)
            {
                try
                {
                    File.Delete(AttachmentPath(ticket.AttachmentFile));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The ticket is already removed; a leftover screenshot file is not a reason to fail.
                }
            }

            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    private void TryDeleteFile(string storedName)
    {
        try
        {
            File.Delete(AttachmentPath(storedName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover file is not a reason to fail the delete.
        }
    }

    private static bool SameUser(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private async Task<List<HelpDeskTicket>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_ticketsFile)) return [];
        await using var stream = File.OpenRead(_ticketsFile);
        return await JsonSerializer.DeserializeAsync<List<HelpDeskTicket>>(stream, Json, cancellationToken) ?? [];
    }

    private async Task WriteAllAsync(List<HelpDeskTicket> tickets, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_ticketsFile)!);
        var temp = _ticketsFile + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, tickets, Json, cancellationToken);
        }
        File.Move(temp, _ticketsFile, overwrite: true);
    }
}
