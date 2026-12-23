using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Lädt und speichert die <see cref="AppSettings"/>.</summary>
public interface ISettingsService
{
    AppSettings Settings { get; }
    void Save();
}

/// <summary>Speichert die Settings als JSON im Benutzerprofil.</summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath;

    /// <summary>Standardort: <c>%APPDATA%/Iperf3Gui/settings.json</c> bzw. <c>~/.config/Iperf3Gui/…</c>.</summary>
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
        // Erst in eine Temp-FilePath schreiben, dann ersetzen: kein halbes JSON bei Absturz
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
            // Beschädigte oder gesperrte FilePath: mit Standardwerten starten
            return new();
        }
    }
}
