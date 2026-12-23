using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Iperf3Gui.Services;

/// <summary>Dateiauswahl als Schnittstelle, damit ViewModels keine Avalonia-Window kennen.</summary>
public interface IFilePicker
{
    /// <summary>Lässt den Nutzer das iperf3-Executable wählen; <c>null</c> bei Disconnected.</summary>
    Task<string?> ChooseIperfAsync();

    /// <summary>Fragt nach einem Speicherort; <c>null</c> bei Disconnected.</summary>
    /// <param name="vorschlag">FileName ohne Endung.</param>
    /// <param name="endung">Endung ohne ParsePoint, z. B. „csv“.</param>
    Task<string?> SaveAsAsync(string vorschlag, string endung);
}

/// <summary>Umsetzung über den StorageProvider des Hauptfensters.</summary>
public sealed class FilePicker(Func<TopLevel?> window) : IFilePicker
{
    public async Task<string?> ChooseIperfAsync()
    {
        if (window()?.StorageProvider is not { CanOpen: true } store)
            return null;

        var dateien = await store.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localization.Instance["DateiIperf3Waehlen"],
            AllowMultiple = false,
        });

        // Nur lokale Dateien haben einen echten Path, den wir starten können
        return dateien.Count > 0 ? dateien[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveAsAsync(string vorschlag, string endung)
    {
        if (window()?.StorageProvider is not { CanSave: true } store)
            return null;

        var filePath = await store.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localization.Instance["DateiExportieren"],
            SuggestedFileName = vorschlag + "." + endung,
            DefaultExtension = endung,
            FileTypeChoices = [new FilePickerFileType(endung.ToUpperInvariant()) { Patterns = ["*." + endung] }],
        });
        return filePath?.TryGetLocalPath();
    }
}
