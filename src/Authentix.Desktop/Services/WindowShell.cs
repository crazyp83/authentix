using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace Authentix.Desktop.Services;

public sealed class WindowShell(Window window) : IShell
{
    public async Task<IReadOnlyList<string>> PickFilesAsync(string title, bool multiple)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = title, AllowMultiple = multiple });
        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickSaveFileAsync(string title, string suggestedName)
    {
        var file = await window.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions { Title = title, SuggestedFileName = suggestedName });
        return file?.TryGetLocalPath();
    }

    public Task CopyAsync(string text) => window.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    public Task OpenAsync(Uri uri) => window.Launcher.LaunchUriAsync(uri);
}
