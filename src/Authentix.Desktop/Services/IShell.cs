namespace Authentix.Desktop.Services;

/// <summary>Window features that view models need.</summary>
public interface IShell
{
    Task<IReadOnlyList<string>> PickFilesAsync(string title, bool multiple);

    Task<string?> PickFolderAsync(string title);

    Task<string?> PickSaveFileAsync(string title, string suggestedName);

    Task CopyAsync(string text);

    Task OpenAsync(Uri uri);
}
