using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Iperf3Gui.Services;

/// <summary>File selection interface that keeps Avalonia windows out of view models.</summary>
public interface IFilePicker
{
    /// <summary>Choose the iperf3 executable; returns <c>null</c> on cancellation.</summary>
    Task<string?> ChooseIperfAsync();

    /// <summary>Choose the file destination; returns <c>null</c> on cancellation.</summary>
    /// <param name="suggestedName">File name without an extension.</param>
    /// <param name="extension">Extension without a dot, such as csv.</param>
    Task<string?> SaveAsAsync(string suggestedName, string extension);
}

/// <summary>File picker backed by the main window storage provider.</summary>
public sealed class FilePicker(Func<TopLevel?> window) : IFilePicker
{
    public async Task<string?> ChooseIperfAsync()
    {
        if (window()?.StorageProvider is not { CanOpen: true } store)
            return null;

        var files = await store.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localization.Instance["ChooseIperfFile"],
            AllowMultiple = false,
        });

        // Only local files have a path we can execute.
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveAsAsync(string suggestedName, string extension)
    {
        if (window()?.StorageProvider is not { CanSave: true } store)
            return null;

        var filePath = await store.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localization.Instance["ExportFile"],
            SuggestedFileName = suggestedName + "." + extension,
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = ["*." + extension] }],
        });
        return filePath?.TryGetLocalPath();
    }
}
