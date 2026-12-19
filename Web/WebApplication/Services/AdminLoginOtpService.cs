using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>One claim of the admin session that starts once the emailed code is entered.</summary>
public sealed record AdminPendingClaim(string Type, string Value);

/// <summary>Outcome of checking an emailed admin sign-in code.</summary>
public enum AdminOtpCheck { Ok, Wrong, Expired, Locked, Missing }

/// <summary>
/// Second sign-in step for the admin portal: after the password and security check pass, a 6-digit code is
/// emailed to the account's address, and the admin session starts only when that code is entered.
/// Only a keyed hash of the code is kept (in memory, for this server), never the code itself.
/// </summary>
public sealed class AdminLoginOtpService(IMemoryCache cache, IEmailDeliveryClient email, ILogger<AdminLoginOtpService> logger)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PendingLifetime = TimeSpan.FromMinutes(15);
    public const int MaxAttempts = 5;
    public const int MaxSends = 5;

    private const string KeyPrefix = "admin-otp:";

    // Only one check at a time per pending sign-in, so wrong-code counting cannot be raced.
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.Ordinal);

    public sealed class PendingLogin
    {
        public required string UserName { get; init; }
        public required string Email { get; init; }
        public required IReadOnlyList<AdminPendingClaim> Claims { get; init; }
        public required byte[] Key { get; init; }
        public byte[] CodeHash { get; set; } = [];
        public DateTimeOffset CodeExpiresUtc { get; set; }
        public DateTimeOffset LastSentUtc { get; set; }
        public int Attempts { get; set; }
        public int Sends { get; set; }
    }

    /// <summary>Creates a pending sign-in and emails its first code. Returns the pending id, or an error to show.</summary>
    public async Task<(string? Id, string? Error)> StartAsync(string userName, string toEmail, IReadOnlyList<AdminPendingClaim> claims, CancellationToken ct)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var pending = new PendingLogin
        {
            UserName = userName,
            Email = toEmail,
            Claims = claims,
            Key = RandomNumberGenerator.GetBytes(32)
        };

        var error = await SendNewCodeAsync(pending, ct);
        if (error is not null) return (null, error);

        cache.Set(KeyPrefix + id, pending, PendingLifetime);
        return (id, null);
    }

    public PendingLogin? Find(string? id) =>
        !string.IsNullOrEmpty(id) && cache.TryGetValue(KeyPrefix + id, out PendingLogin? pending) ? pending : null;

    /// <summary>Sends a fresh code (the old one stops working). Returns an error to show, or null when sent.</summary>
    public async Task<string?> ResendAsync(string? id, CancellationToken ct)
    {
        var pending = Find(id);
        if (pending is null) return "This sign-in has expired. Please sign in again.";

        var wait = pending.LastSentUtc + ResendWait - DateTimeOffset.UtcNow;
        if (wait > TimeSpan.Zero)
            return $"Please wait {Math.Ceiling(wait.TotalSeconds)} seconds before asking for a new code.";
        if (pending.Sends >= MaxSends)
            return "Too many codes have been sent. Please sign in again.";

        return await SendNewCodeAsync(pending, ct);
    }

    /// <summary>Checks a typed code. On Ok the pending sign-in is removed and its claims are returned.</summary>
    public (AdminOtpCheck Result, int TriesLeft, IReadOnlyList<AdminPendingClaim>? Claims, string? UserName) Check(string? id, string? code)
    {
        var pending = Find(id);
        if (pending is null) return (AdminOtpCheck.Missing, 0, null, null);

        lock (Gates.GetOrAdd(id!, _ => new object()))
        {
            if (pending.Attempts >= MaxAttempts) { Remove(id); return (AdminOtpCheck.Locked, 0, null, pending.UserName); }
            if (DateTimeOffset.UtcNow > pending.CodeExpiresUtc) return (AdminOtpCheck.Expired, MaxAttempts - pending.Attempts, null, pending.UserName);

            var typed = new string((code ?? "").Where(char.IsDigit).ToArray());
            if (typed.Length == 6 && CryptographicOperations.FixedTimeEquals(Hash(pending.Key, typed), pending.CodeHash))
            {
                Remove(id);
                return (AdminOtpCheck.Ok, 0, pending.Claims, pending.UserName);
            }

            pending.Attempts++;
            if (pending.Attempts >= MaxAttempts) { Remove(id); return (AdminOtpCheck.Locked, 0, null, pending.UserName); }
            return (AdminOtpCheck.Wrong, MaxAttempts - pending.Attempts, null, pending.UserName);
        }
    }

    public void Remove(string? id)
    {
        if (string.IsNullOrEmpty(id)) return;
        cache.Remove(KeyPrefix + id);
        Gates.TryRemove(id, out _);
    }

    /// <summary>"ha*******et@gmail.com" style, so the page can say where the code went without showing the full address.</summary>
    public static string Mask(string address)
    {
        var at = address.IndexOf('@');
        if (at <= 0) return "your email address";
        var local = address[..at];
        var shown = local.Length <= 2 ? local[..1] + "*" : local[..2] + new string('*', Math.Max(1, local.Length - 4)) + (local.Length > 4 ? local[^2..] : "");
        return shown + address[at..];
    }

    private async Task<string?> SendNewCodeAsync(PendingLogin pending, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var html =
            "<div style=\"font-family:Arial,sans-serif;color:#14123d;max-width:480px\">" +
            "<h2 style=\"color:#5b21d6;margin:0 0 12px\">NEET BEE Admin Portal sign-in</h2>" +
            $"<p>Use this code to finish signing in as <b>{System.Net.WebUtility.HtmlEncode(pending.UserName)}</b>:</p>" +
            $"<p style=\"font-size:32px;font-weight:800;letter-spacing:8px;margin:18px 0\">{code}</p>" +
            $"<p>The code works for {CodeLifetime.TotalMinutes:0} minutes and can be used once.</p>" +
            "<p style=\"color:#8a88ad;font-size:13px\">If you did not try to sign in, someone may know your admin password. " +
            "Change it straight away and tell the main admin.</p></div>";

        EmailSendResult result;
        try
        {
            result = await email.SendAsync([pending.Email], "Your NEET BEE admin sign-in code", html, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Admin sign-in code could not be emailed for {UserName}", pending.UserName);
            return "The sign-in code could not be emailed. Please try again in a moment.";
        }

        if (result.Sent < 1)
        {
            logger.LogError("Admin sign-in code was not emailed for {UserName}: {Error}", pending.UserName, result.Error);
            return "The sign-in code could not be emailed. Please try again in a moment.";
        }

        pending.CodeHash = Hash(pending.Key, code);
        pending.CodeExpiresUtc = DateTimeOffset.UtcNow + CodeLifetime;
        pending.LastSentUtc = DateTimeOffset.UtcNow;
        pending.Attempts = 0;
        pending.Sends++;
        logger.LogInformation("Admin sign-in code emailed for {UserName} (send {Send})", pending.UserName, pending.Sends);
        return null;
    }

    private static byte[] Hash(byte[] key, string code) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(code));
}
