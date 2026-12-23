using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>Ein Lauf in der Verlaufsliste.</summary>
public partial class HistoryEntry(TestResult result, Action geaendert) : ObservableObject
{
    public TestResult Result { get; } = result;

    /// <summary>Erste ParseLine, z. B. „12.12. 13:20 · 192.0.2.1“.</summary>
    public string Title => $"{Result.Timestamp.ToString(Localization.Instance["DatumKurz"], System.Globalization.CultureInfo.InvariantCulture)} · {Result.Configuration.Host}";

    /// <summary>Nach Sprachwechsel: Datum und Zahlen newEntry formatieren.</summary>
    public void RefreshText()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Info));
    }

    /// <summary>Zweite ParseLine, z. B. „TCP · Bidir · ↑ 238 Mbit/s ↓ 644 Mbit/s“.</summary>
    public string Info
    {
        get
        {
            var teile = new List<string> { Result.OptionsSummary };
            if (Result.Average(Direction.Send) is { } s) teile.Add("↑ " + Units.Rate(s));
            if (Result.Average(Direction.Receive) is { } e) teile.Add("↓ " + Units.Rate(e));
            return string.Join(" · ", teile);
        }
    }

    /// <summary>Lauf liegt als Vergleich im Chart.</summary>
    [ObservableProperty] private bool _isCompared;

    /// <summary>
    /// Häkchen nur möglich, solange weniger als drei Vergleiche aktiv sind und der Lauf nicht
    /// gerade selbst angezeigt wird (sonst läge er doppelt im Chart).
    /// </summary>
    [ObservableProperty] private bool _canCompare = true;

    /// <summary>Lauf wird gerade angezeigt: Häkchen ausblenden.</summary>
    [ObservableProperty] private bool _isDisplayed;

    /// <summary>Linienfarbe im Chart, solange der Lauf verglichen wird.</summary>
    [ObservableProperty] private IBrush? _marker;

    partial void OnIsComparedChanged(bool value) => geaendert();
}

/// <summary>Liste gespeicherter Läufe: display, vergleichen, löschen.</summary>
public partial class HistoryViewModel : ViewModelBase
{
    private readonly IHistoryStore _store;
    private readonly LiveViewModel _live;
    private bool _internalUpdate;

    public HistoryViewModel(IHistoryStore store, LiveViewModel live)
    {
        _store = store;
        _live = live;
        foreach (var lauf in store.Runs)
            Entries.Add(NewEntry(lauf));

        Localization.Instance.LanguageChanged += () =>
        {
            foreach (var e in Entries) e.RefreshText();
        };

        // Angezeigter Lauf darf nicht zugleich Vergleich sein
        _live.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LiveViewModel.CurrentResult))
                ExcludeDisplayedRun();
        };

        // Neuer Lauf: save, oben einfügen und als angezeigt markieren
        _live.ResultCompleted += result =>
        {
            _store.Add(result);
            var eintrag = NewEntry(result);
            Entries.Insert(0, eintrag);
            while (Entries.Count > JsonHistoryStore.MaxRuns)
                Entries.RemoveAt(Entries.Count - 1);
            _internalUpdate = true;
            Selected = eintrag;
            _internalUpdate = false;
            UpdateComparison(); // neuer Eintrag wird angezeigt: Häkchen sperren
            OnPropertyChanged(nameof(IsEmpty));
        };
    }

    public ObservableCollection<HistoryEntry> Entries { get; } = [];

    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Gewählter Lauf wird im Chart angezeigt (nicht während eines Tests).</summary>
    [ObservableProperty] private HistoryEntry? _selected;

    partial void OnSelectedChanged(HistoryEntry? value)
    {
        if (!_internalUpdate && value is not null)
            _live.Display(value.Result);
    }

    [RelayCommand]
    private void Delete(HistoryEntry eintrag)
    {
        _store.Remove(eintrag.Result.Id);
        Entries.Remove(eintrag);
        if (eintrag.IsCompared) UpdateComparison();
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Löscht alle Läufe (nach Rückfrage in der Oberfläche).</summary>
    [RelayCommand]
    private void DeleteAll()
    {
        _store.Clear();
        Entries.Clear();
        _live.SetComparison([]);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private HistoryEntry NewEntry(TestResult e) => new(e, UpdateComparison);

    /// <summary>Entfernt den angezeigten Lauf aus dem Vergleich und sperrt sein Häkchen.</summary>
    private void ExcludeDisplayedRun()
    {
        var angezeigt = Entries.FirstOrDefault(e => ReferenceEquals(e.Result, _live.CurrentResult));
        if (angezeigt is { IsCompared: true })
            angezeigt.IsCompared = false; // löst UpdateComparison aus
        else
            UpdateComparison();
    }

    /// <summary>Häkchen geändert: Vergleich im Chart newEntry set und Farben zuordnen.</summary>
    private void UpdateComparison()
    {
        var aktiv = Entries.Where(e => e.IsCompared).ToList();
        _live.SetComparison([.. aktiv.Select(e => e.Result)]);
        for (var i = 0; i < Entries.Count; i++)
        {
            var e = Entries[i];
            var index = aktiv.IndexOf(e);
            var angezeigt = ReferenceEquals(e.Result, _live.CurrentResult);
            e.IsDisplayed = angezeigt;
            e.CanCompare = !angezeigt && (e.IsCompared || aktiv.Count < LiveViewModel.MaxComparisons);
            e.Marker = index >= 0 && index < LiveViewModel.MaxComparisons
                ? new SolidColorBrush(Color.FromUInt32((uint)_live.ComparisonColors[index]))
                : null;
        }
    }

    /// <summary>Nach einem Theme-Wechsel die Markierungsfarben auffrischen.</summary>
    public void RefreshColors() => UpdateComparison();
}
