namespace Authentix.Core.Launch;

/// <summary>
/// DOSBox Staging 0.83.1 quits without an error when a program's own name does not fit DOS 8.3 rules.
/// Folder names and disk images are not affected.
/// </summary>
public static class DosFileName
{
    private const string AllowedSymbols = "!#$%&'()+-@^_`{}~";

    /// <returns>Why DOS cannot run this program, or null when it can or when the path is not a DOS program.</returns>
    public static string? GetProblem(string? path)
    {
        if (Path.GetExtension(path)?.ToLowerInvariant() is not (".exe" or ".com" or ".bat") || Directory.Exists(path))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(path)!;
        return name.Length is > 0 and <= 8 && name.All(c => char.IsAsciiLetterOrDigit(c) || AllowedSymbols.Contains(c))
            ? null
            : $"DOS cannot run '{Path.GetFileName(path)}'. Rename the file to at most 8 letters or digits, without spaces.";
    }
}
