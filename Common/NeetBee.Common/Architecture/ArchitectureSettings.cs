using Microsoft.Extensions.Configuration;

namespace iTutor.Common.Architecture;

/// <summary>How the application is put together at startup.</summary>
public enum ArchitectureMode
{
    /// <summary>The original wiring. Used when the setting is missing or not recognised.</summary>
    Existing,

    /// <summary>Presentation, business and data access layers in one process.</summary>
    ThreeTier,

    /// <summary>Independent services behind the API gateway.</summary>
    Microservices
}

/// <summary>
/// Reads "Architecture:EnableThreeTier". Y / YES / TRUE is three-tier, N / NO / FALSE is microservices
/// (any case, surrounding spaces ignored). Anything else keeps the existing architecture.
/// </summary>
/// <param name="Mode">The selected architecture.</param>
/// <param name="ConfiguredValue">The value as configured, for the startup log. Null when missing.</param>
public sealed record ArchitectureSettings(ArchitectureMode Mode, string? ConfiguredValue)
{
    public const string ConfigurationKey = "Architecture:EnableThreeTier";

    /// <summary>False when the setting is missing or invalid, so the caller can log a warning.</summary>
    public bool IsRecognised => Mode != ArchitectureMode.Existing;

    public static ArchitectureSettings From(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var value = configuration[ConfigurationKey];
        return new ArchitectureSettings(Parse(value), value);
    }

    public static ArchitectureMode Parse(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "Y" or "YES" or "TRUE" => ArchitectureMode.ThreeTier,
        "N" or "NO" or "FALSE" => ArchitectureMode.Microservices,
        _ => ArchitectureMode.Existing
    };
}
