using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Iperf3Gui.Services;

/// <summary>German and English UI strings. XAML binds through the indexer (<c>{l:T Key}</c>) so language changes update existing bindings.</summary>
public sealed class Localization : INotifyPropertyChanged
{
    /// <summary>Supported languages.</summary>
    public static readonly string[] Languages = ["de", "en"];

    /// <summary>Shared instance for XAML and view models.</summary>
    public static Localization Instance { get; } = new();

    private readonly Dictionary<string, Dictionary<string, string>> _translations = [];
    private Dictionary<string, string> _active;

    private Localization()
    {
        foreach (var code in Languages)
            _translations[code] = Load(code);
        _active = _translations["de"];
    }

    /// <summary>Active language, de or en.</summary>
    public string Language { get; private set; } = "de";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the language changes so view models can refresh composed text.</summary>
    public event Action? LanguageChanged;

    /// <summary>Resolve a string key, falling back to German and then the key itself.</summary>
    public string this[string key] =>
        _active.TryGetValue(key, out var t) || _translations["de"].TryGetValue(key, out t) ? t : key;

    /// <summary>Format placeholders using the active culture.</summary>
    public string T(string key, params object?[] values) =>
        values.Length == 0 ? this[key] : string.Format(CultureInfo.CurrentCulture, this[key], values);

    /// <summary>Choose the language, using the system language when <c>null</c>. Number and date formats follow the selected language.</summary>
    public void Set(string? code)
    {
        code = code is not null && _translations.ContainsKey(code) ? code : SystemLanguage();
        var culture = CultureInfo.GetCultureInfo(code == "de" ? "de-DE" : "en-US");
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;

        if (code == Language) return;
        Language = code;
        _active = _translations[code];
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        LanguageChanged?.Invoke();
    }

    // Remember the system culture before Set changes it.
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    private static string SystemLanguage() => LanguageFor(SystemCulture);

    /// <summary>Select German for German systems and English otherwise.</summary>
    public static string LanguageFor(CultureInfo culture) => culture.TwoLetterISOLanguageName == "de" ? "de" : "en";

    /// <summary>Return all keys in a language so tests can verify coverage.</summary>
    public IReadOnlyCollection<string> Keys(string code) => _translations[code].Keys;

    private static Dictionary<string, string> Load(string code)
    {
        using var stream = typeof(Localization).Assembly.GetManifestResourceStream($"Iperf3Gui.Languages.{code}.json")
            ?? throw new InvalidOperationException($"Sprachdatei {code}.json fehlt.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
