using System.Text.Json;

namespace iTutor.Web.Services;

/// <summary>
/// Maintenance mode switched on and off from Admin > System Maintenance > Maintenance Mode. The state is kept in
/// App_Data\maintenance-mode.json, so it survives a restart and needs no database (App_Data is writable on the
/// hosting and never served to visitors). App:SystemInMaintenance = "Y" in configuration still works as well.
/// </summary>
public static class MaintenanceSwitch
{
    public sealed record State(bool On, string? ChangedBy, DateTimeOffset? ChangedUtc, string? Note);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly object Gate = new();
    private static string? _file;
    private static volatile State _state = new(false, null, null, null);

    /// <summary>True while an admin has switched maintenance mode on.</summary>
    public static bool IsOn => _state.On;

    public static State Current => _state;

    /// <summary>Reads the saved state once at start-up.</summary>
    public static void Initialize(string contentRoot, ILogger logger)
    {
        _file = Path.Combine(contentRoot, "App_Data", "maintenance-mode.json");
        try
        {
            if (File.Exists(_file))
                _state = JsonSerializer.Deserialize<State>(File.ReadAllText(_file), Json) ?? _state;
            if (_state.On)
                logger.LogWarning("Maintenance mode is ON (switched on by {By} at {When}). Visitors see the maintenance page.",
                    _state.ChangedBy, _state.ChangedUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(ex, "Could not read {File}; maintenance mode starts switched off.", _file);
        }
    }

    /// <summary>Switches maintenance mode on or off and saves it. Throws when the file cannot be written.</summary>
    public static void Set(bool on, string actor, string? note)
    {
        var file = _file ?? throw new InvalidOperationException("MaintenanceSwitch.Initialize has not run.");
        var next = new State(on, actor, DateTimeOffset.UtcNow, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(next, Json));
            _state = next;
        }
    }
}
