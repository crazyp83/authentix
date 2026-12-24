namespace Authentix.Core.Roms;

/// <summary>The top-level folders 86Box searches inside a ROM root.</summary>
public static class RomCategories
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "machines", "video", "sound", "scsi", "network", "hdd", "floppy", "printer", "rtc",
    };

    public static bool IsRomPath(string relativePath) => FromPath(relativePath) == relativePath;

    /// <summary>The part of a path from its first category folder onwards, or null.</summary>
    public static string? FromPath(string path)
    {
        var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var start = Array.FindIndex(segments, Names.Contains);
        return start >= 0 && start < segments.Length - 1
            ? string.Join('/', [segments[start].ToLowerInvariant(), .. segments[(start + 1)..]])
            : null;
    }
}
