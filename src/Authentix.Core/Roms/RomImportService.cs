using Authentix.Core.Archives;
using Authentix.Core.Common;

namespace Authentix.Core.Roms;

public enum RomImportOutcome
{
    Imported,
    AlreadyPresent,
    Unrecognized,
    Conflict,
    Skipped,
}

/// <param name="Destination">Relative to the user ROM folder. Null when nothing was copied.</param>
public sealed record RomImportItem(string Source, string? Destination, RomImportOutcome Outcome, string Detail);

/// <summary>Copies user-supplied ROMs into the folder structure 86Box expects.</summary>
public sealed class RomImportService(AppPaths paths, RomLibrary library, SafeArchiveExtractor extractor)
{
    private const long MaxRomSize = 32L << 20;
    private const string UnsortedDir = "unsorted";

    private static readonly HashSet<string> NonRomExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".nfo", ".pdf", ".htm", ".html", ".doc", ".jpg", ".jpeg", ".png", ".gif", ".url", ".ini",
        ".cfg", ".json", ".xml", ".exe", ".dll", ".com", ".bat", ".zip", ".7z", ".rar",
    };

    /// <param name="overwrite">
    /// Replaces or overrides existing files that differ. By default only verified ROMs and XTIDE upgrades may.
    /// </param>
    public async Task<IReadOnlyList<RomImportItem>> ImportAsync(
        IEnumerable<string> sources, bool overwrite = false, CancellationToken ct = default)
    {
        var results = new List<RomImportItem>();
        var known = BuildIndex();
        foreach (var source in sources)
        {
            RomSourcePolicy.EnsureLocalImport(source);
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
            if (Directory.Exists(path))
            {
                await ImportFolderAsync(path, path, known, overwrite, results, ct).ConfigureAwait(false);
            }
            else if (File.Exists(path))
            {
                await ImportFileOrZipAsync(path, Path.GetFileName(path), known, overwrite, results, ct).ConfigureAwait(false);
            }
            else
            {
                throw new AuthentixException($"{source} was not found.");
            }
        }

        return results;
    }

    private async Task ImportFolderAsync(
        string folder, string label, Index known, bool overwrite, List<RomImportItem> results, CancellationToken ct)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var parent = Path.GetDirectoryName(folder) ?? folder;
        var dataDir = paths.DataDir + Path.DirectorySeparatorChar;
        // Listed up front so files copied during the import are never picked up again.
        var files = Directory.EnumerateFiles(folder, "*", options)
            .Where(f => !f.StartsWith(dataDir, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        foreach (var file in files)
        {
            // The chosen folder's own name is kept because it may be a category, such as "machines".
            await ImportFileOrZipAsync(file, Path.GetRelativePath(parent, file), known, overwrite, results, ct)
                .ConfigureAwait(false);
        }

        if (files.Count == 0)
        {
            results.Add(new RomImportItem(label, null, RomImportOutcome.Skipped, "The folder has no files"));
        }
    }

    private async Task ImportFileOrZipAsync(
        string file, string label, Index known, bool overwrite, List<RomImportItem> results, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            results.Add(ImportFile(file, label, known, overwrite));
            return;
        }

        using var staging = paths.CreateStaging();
        await extractor.ExtractAsync(file, staging.FullPath, ct: ct).ConfigureAwait(false);
        foreach (var entry in Directory.EnumerateFiles(staging.FullPath, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            results.Add(ImportFile(entry, Path.GetRelativePath(staging.FullPath, entry), known, overwrite));
        }
    }

    private RomImportItem ImportFile(string file, string label, Index known, bool overwrite)
    {
        label = label.Replace('\\', '/');
        if (new FileInfo(file).Length is 0 or > MaxRomSize)
        {
            return new RomImportItem(label, null, RomImportOutcome.Skipped, "Too small or too large to be a ROM");
        }

        var hash = RomHasher.Compute(file);
        if (known.ByHash.TryGetValue(hash.Sha256, out var matches))
        {
            var placed = matches.Select(m => Place(file, label, m, hash, overwrite: true, "Recognized by checksum")).ToList();
            return placed.FirstOrDefault(p => p.Outcome == RomImportOutcome.Imported) ?? placed[0];
        }

        if (XtideRom.TryIdentify(file) is { } xtide)
        {
            // An unconfigured image does not boot, so it must not take the place of a working one.
            if (!xtide.IsConfigured && !overwrite)
            {
                return new RomImportItem(label, null, RomImportOutcome.Skipped,
                    $"XTIDE Universal BIOS {xtide.Version} must be saved with XTIDECFG first");
            }

            var destination = $"hdd/xtide/{Path.GetFileName(file).ToLowerInvariant()}";
            return Place(file, label, destination, hash, overwrite || IsXtideUpgrade(destination, xtide),
                $"XTIDE Universal BIOS {xtide.Version}");
        }

        if (NonRomExtensions.Contains(Path.GetExtension(file)))
        {
            return new RomImportItem(label, null, RomImportOutcome.Skipped, "Not a ROM file");
        }

        if (RomCategories.FromPath(label) is { } structured)
        {
            return Place(file, label, structured, hash, overwrite, "Placed by folder; checksum not in a profile");
        }

        if (known.ByName.TryGetValue(Path.GetFileName(file), out var named))
        {
            return Place(file, label, named, hash, overwrite, "Placed by name; checksum does not match");
        }

        var unsorted = $"{UnsortedDir}/{hash.Crc32}-{Path.GetFileName(file)}";
        var item = Place(file, label, unsorted, hash, overwrite, "Not recognized. Import its folder to keep the structure");
        return item.Outcome == RomImportOutcome.Imported ? item with { Outcome = RomImportOutcome.Unrecognized } : item;
    }

    private bool IsXtideUpgrade(string destination, XtideRom candidate)
    {
        return library.FindFile(destination) is { } existing
            && (XtideRom.TryIdentify(existing) is not { IsConfigured: true } current
                || (candidate.Revision ?? 0) >= (current.Revision ?? 0));
    }

    private RomImportItem Place(
        string file, string label, string relative, RomFingerprint hash, bool overwrite, string detail)
    {
        var destination = SafeArchiveExtractor.ResolveEntryPath(paths.UserRomsDir, relative);
        // The official set counts too: user files are searched first and would hide a good ROM there.
        if (library.FindFile(relative) is { } existing)
        {
            if (RomHasher.Compute(existing) == hash)
            {
                return new RomImportItem(label, relative, RomImportOutcome.AlreadyPresent, detail);
            }

            if (!overwrite)
            {
                return new RomImportItem(
                    label, null, RomImportOutcome.Conflict, $"A different {relative} already exists and was kept");
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temp = destination + ".importing";
        File.Copy(file, temp, overwrite: true);
        File.SetAttributes(temp, FileAttributes.Normal);
        File.Move(temp, destination, overwrite: true);
        return new RomImportItem(label, relative, RomImportOutcome.Imported, detail);
    }

    private Index BuildIndex()
    {
        // The synced set recognizes far more files than the built-in profiles do.
        var files = library.Profiles.SelectMany(p => p.Files).Concat(library.GetOfficialSet()?.Files ?? []).ToList();
        return new Index(
            files.GroupBy(f => f.Sha256, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(f => f.Path).Distinct().ToList(), StringComparer.OrdinalIgnoreCase),
            files.GroupBy(f => Path.GetFileName(f.Path), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Select(f => f.Path).Distinct().Count() == 1)
                .ToDictionary(g => g.Key, g => g.First().Path, StringComparer.OrdinalIgnoreCase));
    }

    private sealed record Index(Dictionary<string, List<string>> ByHash, Dictionary<string, string> ByName);
}
