using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Load and save application settings.</summary>
public interface ISettingsService
{
    AppSettings Settings { get; }
    void Save();
}

/// <summary>Store settings as JSON in the user profile.</summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath;

    /// <summary>Default location within the user application-data directory, <c>Iperf3Gui/einstellungen.json</c>.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Iperf3Gui", "einstellungen.json");

    public JsonSettingsService(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPath;
        Settings = Load(_filePath);
    }

    public AppSettings Settings { get; }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        // Write the new settings to a temporary file before replacing the old file.
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Settings, JsonOptions));
        File.Move(temp, _filePath, overwrite: true);
    }

    private static AppSettings Load(string filePath)
    {
        try
        {
            return File.Exists(filePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(filePath)) ?? new()
                : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Use default settings if the file is damaged or inaccessible.
            return new();
        }
    }
}
