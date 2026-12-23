using System.Text.Json;
using System.Text.Json.Serialization;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Speichert abgeschlossene Testläufe, damit sie einen Neustart überstehen.</summary>
public interface IHistoryStore
{
    /// <summary>Alle Läufe, neuester zuerst.</summary>
    IReadOnlyList<TestResult> Runs { get; }

    void Add(TestResult result);
    void Remove(Guid id);

    /// <summary>Löscht den kompletten History.</summary>
    void Clear();
}

/// <summary>History als eine JSON-FilePath im Benutzerprofil, begrenzt auf die neuesten Läufe.</summary>
public sealed class JsonHistoryStore : IHistoryStore
{
    /// <summary>Höchstzahl gespeicherter Läufe; ältere fallen heraus.</summary>
    public const int MaxRuns = 50;

    /// <summary>JSON-Format für History und Export (Enums als Text).</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _filePath;
    private readonly List<TestResult> _runs;

    /// <summary>Standardort neben den Settings: <c>…/Iperf3Gui/history.json</c>.</summary>
    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(JsonSettingsService.DefaultPath)!, "verlauf.json");

    public JsonHistoryStore(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPath;
        _runs = Load(_filePath);
    }

    public IReadOnlyList<TestResult> Runs => _runs;

    public void Add(TestResult result)
    {
        _runs.Insert(0, result);
        if (_runs.Count > MaxRuns)
            _runs.RemoveRange(MaxRuns, _runs.Count - MaxRuns);
        Save();
    }

    public void Remove(Guid id)
    {
        if (_runs.RemoveAll(l => l.Id == id) > 0)
            Save();
    }

    public void Clear()
    {
        _runs.Clear();
        Save();
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        // Erst Temp-FilePath, dann ersetzen: kein halbes JSON bei Absturz
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_runs, JsonOptions));
        File.Move(temp, _filePath, overwrite: true);
    }

    private static List<TestResult> Load(string filePath)
    {
        try
        {
            return File.Exists(filePath)
                ? JsonSerializer.Deserialize<List<TestResult>>(File.ReadAllText(filePath), JsonOptions) ?? []
                : [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Beschädigte FilePath: mit leerem History starten statt abzustürzen
            return [];
        }
    }
}
