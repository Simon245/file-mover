using System.Text.Json;
using System.Text.Json.Serialization;
using FileMover.Core.Storage;

namespace FileMover.Core.Settings;

/// <param name="Settings">The settings to use.</param>
/// <param name="Warning">Set when the file was unreadable and defaults are being used (FR-SET-2).</param>
public sealed record SettingsLoadResult(AppSettings Settings, string? Warning);

/// <summary>Loads and saves <c>settings.json</c> (FR-SET-1, FR-SET-2, D8).</summary>
public sealed class SettingsStore(AppStorage storage)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public SettingsLoadResult Load()
    {
        var path = storage.SettingsFile;
        if (!File.Exists(path))
        {
            return new SettingsLoadResult(AppSettings.Default, null);
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions)
                ?? throw new JsonException("The file is empty.");
            return new SettingsLoadResult(settings.Sanitized(), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new SettingsLoadResult(
                AppSettings.Default,
                $"Your settings couldn't be read, so the defaults are being used. ({ex.Message})");
        }
    }

    /// <summary>Saves atomically: writes a temporary file, then swaps it in, so a crash can't leave half a file.</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(storage.Folder);
        var path = storage.SettingsFile;
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporary, path, overwrite: true);
    }
}
