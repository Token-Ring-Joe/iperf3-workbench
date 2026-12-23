using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>An entry in the run history.</summary>
public partial class HistoryEntry(TestResult result, Action changed) : ObservableObject
{
    public TestResult Result { get; } = result;

    /// <summary>First line shows the date, time and target host.</summary>
    public string Title => $"{Result.Timestamp.ToString(Localization.Instance["ShortDate"], System.Globalization.CultureInfo.InvariantCulture)} · {Result.Configuration.Host}";

    /// <summary>Refresh the date and number formats after a language change.</summary>
    public void RefreshText()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Info));
    }

    /// <summary>Second line shows options and summary throughput by direction.</summary>
    public string Info
    {
        get
        {
            var parts = new List<string> { Result.OptionsSummary };
            if (Result.Average(Direction.Send) is { } s) parts.Add("↑ " + Units.Rate(s));
            if (Result.Average(Direction.Receive) is { } e) parts.Add("↓ " + Units.Rate(e));
            return string.Join(" · ", parts);
        }
    }

    /// <summary>The run is overlaid on the chart.</summary>
    [ObservableProperty] private bool _isCompared;

    /// <summary>A run can be compared if fewer than three comparisons are active and the run is not already selected.</summary>
    [ObservableProperty] private bool _canCompare = true;

    /// <summary>Hide the comparison checkbox for the displayed run.</summary>
    [ObservableProperty] private bool _isDisplayed;

    /// <summary>Chart line color for the compared run.</summary>
    [ObservableProperty] private IBrush? _marker;

    partial void OnIsComparedChanged(bool value) => changed();
}

/// <summary>View, compare and delete saved runs.</summary>
public partial class HistoryViewModel : ViewModelBase
{
    private readonly IHistoryStore _store;
    private readonly LiveViewModel _live;
    private bool _internalUpdate;

    public HistoryViewModel(IHistoryStore store, LiveViewModel live)
    {
        _store = store;
        _live = live;
        foreach (var run in store.Runs)
            Entries.Add(NewEntry(run));

        Localization.Instance.LanguageChanged += () =>
        {
            foreach (var e in Entries) e.RefreshText();
        };

        // The displayed run cannot also be a comparison.
        _live.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LiveViewModel.CurrentResult))
                ExcludeDisplayedRun();
        };

        // Save completed runs, insert them at the top and select them.
        _live.ResultCompleted += result =>
        {
            _store.Add(result);
            var entry = NewEntry(result);
            Entries.Insert(0, entry);
            while (Entries.Count > JsonHistoryStore.MaxRuns)
                Entries.RemoveAt(Entries.Count - 1);
            _internalUpdate = true;
            Selected = entry;
            _internalUpdate = false;
            UpdateComparison(); // Disable comparison for the displayed entry.
            OnPropertyChanged(nameof(IsEmpty));
        };
    }

    public ObservableCollection<HistoryEntry> Entries { get; } = [];

    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Display the selected run when no test is running.</summary>
    [ObservableProperty] private HistoryEntry? _selected;

    partial void OnSelectedChanged(HistoryEntry? value)
    {
        if (!_internalUpdate && value is not null)
            _live.Display(value.Result);
    }

    [RelayCommand]
    private void Delete(HistoryEntry entry)
    {
        _store.Remove(entry.Result.Id);
        Entries.Remove(entry);
        if (entry.IsCompared) UpdateComparison();
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Clear the history after confirmation in the UI.</summary>
    [RelayCommand]
    private void DeleteAll()
    {
        _store.Clear();
        Entries.Clear();
        _live.SetComparison([]);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private HistoryEntry NewEntry(TestResult e) => new(e, UpdateComparison);

    /// <summary>Remove the displayed run from comparisons and disable its checkbox.</summary>
    private void ExcludeDisplayedRun()
    {
        var displayed = Entries.FirstOrDefault(e => ReferenceEquals(e.Result, _live.CurrentResult));
        if (displayed is { IsCompared: true })
            displayed.IsCompared = false; // Triggers comparison update.
        else
            UpdateComparison();
    }

    /// <summary>Rebuild the comparisons and assign their colors.</summary>
    private void UpdateComparison()
    {
        var active = Entries.Where(e => e.IsCompared).ToList();
        _live.SetComparison([.. active.Select(e => e.Result)]);
        for (var i = 0; i < Entries.Count; i++)
        {
            var e = Entries[i];
            var index = active.IndexOf(e);
            var displayed = ReferenceEquals(e.Result, _live.CurrentResult);
            e.IsDisplayed = displayed;
            e.CanCompare = !displayed && (e.IsCompared || active.Count < LiveViewModel.MaxComparisons);
            e.Marker = index >= 0 && index < LiveViewModel.MaxComparisons
                ? new SolidColorBrush(Color.FromUInt32((uint)_live.ComparisonColors[index]))
                : null;
        }
    }

    /// <summary>Refresh comparison colors after a theme change.</summary>
    public void RefreshColors() => UpdateComparison();
}
