using System.Text.Json;
using System.Text.Json.Serialization;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Persist completed test runs across application restarts.</summary>
public interface IHistoryStore
{
    /// <summary>All runs, newest first.</summary>
    IReadOnlyList<TestResult> Runs { get; }

    void Add(TestResult result);
    void Remove(Guid id);

    /// <summary>Clear all saved runs.</summary>
    void Clear();
}

/// <summary>JSON history file in the user profile, capped to the latest runs.</summary>
public sealed class JsonHistoryStore : IHistoryStore
{
    /// <summary>Maximum saved runs; older runs are removed.</summary>
    public const int MaxRuns = 50;

    /// <summary>Shared JSON format for history and export, with enum values as strings.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _filePath;
    private readonly List<TestResult> _runs;

    /// <summary>Default location alongside the settings file, <c>…/Iperf3Gui/verlauf.json</c>.</summary>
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
        // Write a temporary file before atomically replacing the previous history.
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
            // Use an empty history if the existing file cannot be loaded.
            return [];
        }
    }
}
