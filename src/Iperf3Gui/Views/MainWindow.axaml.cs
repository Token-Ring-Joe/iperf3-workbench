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
    /// <summary>Parameterless constructor used by the XAML designer.</summary>
    public MainWindow() => InitializeComponent();

    /// <summary>Dependency injection constructor that checks iperf3 after opening the window.</summary>
    public MainWindow(MainViewModel viewModel) : this()
    {
        DataContext = viewModel;
        Opened += async (_, _) => await viewModel.Start.CheckAsync();
        // Stop running tests and servers when the window closes.
        Closing += (_, _) => { viewModel.Live.Stop(); viewModel.Server.Stop(); };

        // Read chart colors from theme resources and refresh after theme changes.
        ApplyChartColors(viewModel);
        ActualThemeVariantChanged += (_, _) => ApplyChartColors(viewModel);

        viewModel.ChartAsPng = SaveChart;
    }

    /// <summary>After confirming deletion, delete the runs before closing the flyout. Closing first would detach the command binding.</summary>
    private async void CopyCommand_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(vm.CommandLine);
    }

    private void DeleteAll_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.History.DeleteAllCommand.Execute(null);
        ClearHistoryButton.Flyout?.Hide();
    }

    /// <summary>Render the chart card without the export button and save it as PNG.</summary>
    private void SaveChart(string path)
    {
        // Render at one-to-one scale to avoid oversized output on high-DPI displays.
        var b = ChartCard.Bounds;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)b.Width, (int)b.Height));
        ExportButton.Opacity = 0;
        try { bitmap.Render(ChartCard); }
        finally { ExportButton.Opacity = 1; }
        using var filePath = File.Create(path);
        bitmap.Save(filePath, new PngBitmapEncoderOptions());
    }

    private void ApplyChartColors(MainViewModel vm)
    {
        vm.Live.SetColors(
            ReadColor("SendColor"), ReadColor("ReceiveColor"), ReadColor("SecondaryText"), ReadColor("Divider"),
            [ReadColor("ComparisonColor1"), ReadColor("ComparisonColor2"), ReadColor("ComparisonColor3")]);
        vm.History.RefreshColors();
    }

    /// <summary>Read a color or solid color brush from the current theme.</summary>
    private SKColor ReadColor(string key)
    {
        this.TryFindResource(key, ActualThemeVariant, out var value);
        var c = value switch
        {
            Color readColor => readColor,
            ISolidColorBrush brush => brush.Color,
            _ => Colors.Gray,
        };
        return new SKColor(c.R, c.G, c.B, c.A);
    }
}
