using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Iperf3Gui.ViewModels;
using SkiaSharp;

namespace Iperf3Gui.Views;

public partial class MainWindow : Window
{
    /// <summary>Parameterloser Konstruktor für den XAML-Designer.</summary>
    public MainWindow() => InitializeComponent();

    /// <summary>Konstruktor für DI: setzt das ViewModel und startet den iperf3-Check nach dem Öffnen.</summary>
    public MainWindow(MainViewModel viewModel) : this()
    {
        DataContext = viewModel;
        Opened += async (_, _) => await viewModel.Start.CheckAsync();
        // Laufenden Test beim Schließen terminate, damit kein iperf3-Prozess übrig bleibt
        Closing += (_, _) => { viewModel.Live.Stop(); viewModel.Server.Stop(); };

        // Diagrammfarben aus den Theme-Ressourcen, auch bei Wechsel zur Laufzeit
        ApplyChartColors(viewModel);
        ActualThemeVariantChanged += (_, _) => ApplyChartColors(viewModel);

        viewModel.ChartAsPng = SaveChart;
    }

    /// <summary>
    /// Löschen bestätigt: erst löschen, dann Rückfrage schließen. Über eine Command-Bindung ging das
    /// nicht, weil das Schließen die Bindung im Flyout löst, bevor der Befehl läuft.
    /// </summary>
    private async void CopyCommand_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(vm.CommandLine);
    }

    private void DeleteAll_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.History.DeleteAllCommand.Execute(null);
        AlleLoeschenKnopf.Flyout?.Hide();
    }

    /// <summary>Rendert die Chart-Karte (ohne Export-Knopf) und speichert sie als PNG.</summary>
    private void SaveChart(string path)
    {
        // Hinweis: Mit höherer DPI skaliert das RenderTargetBitmap den Inhalt doppelt, daher 1:1
        var b = ChartCard.Bounds;
        using var bild = new RenderTargetBitmap(new PixelSize((int)b.Width, (int)b.Height));
        ExportKnopf.Opacity = 0;
        try { bild.Render(ChartCard); }
        finally { ExportKnopf.Opacity = 1; }
        using var filePath = File.Create(path);
        bild.Save(filePath, new PngBitmapEncoderOptions());
    }

    private void ApplyChartColors(MainViewModel vm)
    {
        vm.Live.SetColors(
            ReadColor("FarbeSenden"), ReadColor("FarbeEmpfangen"), ReadColor("TextSekundaer"), ReadColor("Trennlinie"),
            [ReadColor("FarbeVergleich1"), ReadColor("FarbeVergleich2"), ReadColor("FarbeVergleich3")]);
        vm.History.RefreshColors();
    }

    /// <summary>Liest eine ReadColor (Color oder SolidColorBrush) aus den Ressourcen des aktuellen Themes.</summary>
    private SKColor ReadColor(string key)
    {
        this.TryFindResource(key, ActualThemeVariant, out var wert);
        var c = wert switch
        {
            Color readColor => readColor,
            ISolidColorBrush pinsel => pinsel.Color,
            _ => Colors.Gray,
        };
        return new SKColor(c.R, c.G, c.B, c.A);
    }
}
