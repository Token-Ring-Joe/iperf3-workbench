using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Iperf3Gui.Services;

/// <summary>
/// Texte der Oberfläche in Deutsch und Englisch. XAML bindet über den Indexer
/// (<c>{l:T Key}</c>); bei Sprachwechsel aktualisieren sich alle Bindungen.
/// </summary>
public sealed class Localization : INotifyPropertyChanged
{
    /// <summary>Unterstützte Languages.</summary>
    public static readonly string[] Languages = ["de", "en"];

    /// <summary>Gemeinsame Instance für XAML und ViewModels.</summary>
    public static Localization Instance { get; } = new();

    private readonly Dictionary<string, Dictionary<string, string>> _texte = [];
    private Dictionary<string, string> _aktiv;

    private Localization()
    {
        foreach (var code in Languages)
            _texte[code] = Load(code);
        _aktiv = _texte["de"];
    }

    /// <summary>Aktive Language („de“ oder „en“).</summary>
    public string Language { get; private set; } = "de";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Language wurde gewechselt (für Texte, die ViewModels selbst zusammensetzen).</summary>
    public event Action? LanguageChanged;

    /// <summary>Text zu einem Schlüssel; fehlt er, deutscher Text, sonst der Schlüssel selbst.</summary>
    public string this[string key] =>
        _aktiv.TryGetValue(key, out var t) || _texte["de"].TryGetValue(key, out t) ? t : key;

    /// <summary>Text mit Platzhaltern {0}, {1} … in der aktiven Kultur.</summary>
    public string T(string key, params object?[] values) =>
        values.Length == 0 ? this[key] : string.Format(CultureInfo.CurrentCulture, this[key], values);

    /// <summary>
    /// Setzt die Language; <c>null</c> = Systemsprache (Deutsch, wenn das System Deutsch ist, sonst Englisch).
    /// Zahlen- und Datumsformat folgen der Language.
    /// </summary>
    public void Set(string? code)
    {
        code = code is not null && _texte.ContainsKey(code) ? code : SystemLanguage();
        var kultur = CultureInfo.GetCultureInfo(code == "de" ? "de-DE" : "en-US");
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = kultur;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = kultur;

        if (code == Language) return;
        Language = code;
        _aktiv = _texte[code];
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        LanguageChanged?.Invoke();
    }

    // Systemsprache beim Programmstart merken, bevor Set die Kultur ändert
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    private static string SystemLanguage() => LanguageFor(SystemCulture);

    /// <summary>Vorauswahl beim ersten Start: Deutsch bei deutscher Systemsprache, sonst Englisch.</summary>
    public static string LanguageFor(CultureInfo kultur) => kultur.TwoLetterISOLanguageName == "de" ? "de" : "en";

    /// <summary>Alle Schlüssel einer Language (für Tests auf Vollständigkeit).</summary>
    public IReadOnlyCollection<string> Key(string code) => _texte[code].Keys;

    private static Dictionary<string, string> Load(string code)
    {
        using var strom = typeof(Localization).Assembly.GetManifestResourceStream($"Iperf3Gui.Languages.{code}.json")
            ?? throw new InvalidOperationException($"Sprachdatei {code}.json fehlt.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(strom) ?? [];
    }
}
