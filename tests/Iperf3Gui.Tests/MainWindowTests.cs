using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Headless.XUnit;
using Iperf3Gui.Core.Models;
using Iperf3Gui.ViewModels;
using Iperf3Gui.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Iperf3Gui.Tests;

public class MainWindowTests
{
    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/bin/iperf3", new IperfVersion(3, 22, 1));

    [AvaloniaFact]
    public void DI_liefert_Hauptfenster_mit_ViewModel()
    {
        using var services = App.ConfigureServices();
        var window = services.GetRequiredService<MainWindow>();
        Assert.IsType<MainViewModel>(window.DataContext);
    }

    [AvaloniaFact]
    public void Hauptansicht_wird_gerendert()
    {
        var (window, services) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = services;

        Assert.True(window.Chart.Bounds.Width > 0 && window.Chart.Bounds.Height > 0);

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Screenshot.Save(frame, "leere-hauptansicht.png");
        Assert.True(Screenshot.ColorCount(frame) > 10, "Frame wirkt leer – Oberfläche nicht gezeichnet?");
    }

    [Theory]
    [InlineData(905d, "Mbit/s")]
    [InlineData(0.5d, "Mbit/s")]
    public void Tooltip_Durchsatz_hat_Einheit(double mbit, string einheit) =>
        Assert.EndsWith(" " + einheit, MainViewModel.FormatMbit(mbit));

    [Fact]
    public void Tooltip_Zeit_hat_Einheit() =>
        Assert.Equal("3 s", MainViewModel.FormatSeconds(3));
}

/// <summary>Hilfen für Bildschirmfotos aus Headless-Tests.</summary>
internal static class Screenshot
{
    /// <summary>Legt das Bild neben den Testbinärdateien ab (Sichtprüfung).</summary>
    public static void Save(WriteableBitmap bild, string name)
    {
        using var filePath = File.Create(Path.Combine(AppContext.BaseDirectory, name));
        bild.Save(filePath, new PngBitmapEncoderOptions());
    }

    /// <summary>Zählt unterschiedliche Pixelfarben als grobes Maß für gezeichneten Inhalt.</summary>
    public static int ColorCount(WriteableBitmap bild)
    {
        using var puffer = bild.Lock();
        var bytes = new byte[puffer.RowBytes * puffer.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(puffer.Address, bytes, 0, bytes.Length);
        var farben = new HashSet<int>();
        for (var i = 0; i + 3 < bytes.Length; i += 4)
            farben.Add(BitConverter.ToInt32(bytes, i));
        return farben.Count;
    }
}
