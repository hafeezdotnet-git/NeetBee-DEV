using System.Net;
using System.Net.Sockets;

namespace iTutor.Web.Filters;

// Lets only approved network locations open the admin pages (every path under /Admin).
// Configured by AdminAccess:AllowedIpRanges, e.g. ["203.0.113.10", "198.51.100.0/24"].
// An empty list means no IP restriction, so nothing is locked out until a range is set.
// Behind Azure, the client address comes from X-Forwarded-For (see Program.cs).
public sealed class AdminIpRestrictionMiddleware(
    RequestDelegate next,
    IConfiguration configuration,
    ILogger<AdminIpRestrictionMiddleware> logger)
{
    private readonly List<(IPAddress Network, int PrefixLength)> _ranges =
        ParseRanges(configuration.GetSection("AdminAccess:AllowedIpRanges").Get<string[]>() ?? []);

    public async Task InvokeAsync(HttpContext context)
    {
        if (_ranges.Count == 0
            || !context.Request.Path.StartsWithSegments("/Admin", StringComparison.OrdinalIgnoreCase)
            || IsAllowed(context.Connection.RemoteIpAddress))
        {
            await next(context);
            return;
        }

        logger.LogWarning("Admin access blocked from {RemoteIp} for {Path}",
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", context.Request.Path);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Admin access is restricted to approved network locations.");
    }

    private bool IsAllowed(IPAddress? address)
    {
        if (address is null)
            return false;

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        foreach (var (network, prefix) in _ranges)
        {
            if (network.AddressFamily != address.AddressFamily)
                continue;

            if (IsInRange(address, network, prefix))
                return true;
        }

        return false;
    }

    private static bool IsInRange(IPAddress address, IPAddress network, int prefix)
    {
        var a = address.GetAddressBytes();
        var n = network.GetAddressBytes();
        var fullBytes = prefix / 8;
        var remainingBits = prefix % 8;

        for (var i = 0; i < fullBytes; i++)
        {
            if (a[i] != n[i])
                return false;
        }

        if (remainingBits == 0)
            return true;

        var mask = (byte)(0xFF << (8 - remainingBits));
        return (a[fullBytes] & mask) == (n[fullBytes] & mask);
    }

    private static List<(IPAddress Network, int PrefixLength)> ParseRanges(string[] entries)
    {
        var ranges = new List<(IPAddress, int)>();

        foreach (var entry in entries.Where(e => !string.IsNullOrWhiteSpace(e)))
        {
            var parts = entry.Trim().Split('/');
            if (!IPAddress.TryParse(parts[0], out var ip))
                throw new InvalidOperationException($"AdminAccess:AllowedIpRanges has an invalid address: {entry}");

            var maxPrefix = ip.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
            var prefix = maxPrefix;

            if (parts.Length == 2)
            {
                if (!int.TryParse(parts[1], out prefix) || prefix < 0 || prefix > maxPrefix)
                    throw new InvalidOperationException($"AdminAccess:AllowedIpRanges has an invalid range: {entry}");
            }
            else if (parts.Length > 2)
            {
                throw new InvalidOperationException($"AdminAccess:AllowedIpRanges has an invalid range: {entry}");
            }

            ranges.Add((ip, prefix));
        }

        return ranges;
    }
}
