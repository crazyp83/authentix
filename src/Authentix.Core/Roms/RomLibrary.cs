using System.Text.Json;
using Authentix.Core.Backends;
using Authentix.Core.Common;

namespace Authentix.Core.Roms;

/// <summary>Locates installed ROMs and validates them against profiles.</summary>
public sealed class RomLibrary(
    AppPaths paths, EmulatorManager emulators, IReadOnlyList<RomProfile>? profiles = null)
{
    internal const string ManifestName = ".authentix-manifest.json";

    private readonly JsonFileStore<XtideUpstream?> _xtideUpstream =
        new(paths.XtideUpstreamFile, CoreJson.Default.XtideUpstream!, () => null);

    public IReadOnlyList<RomProfile> Profiles { get; } = profiles ?? RomProfileCatalog.BuiltIn;

    public XtideUpstream? XtideUpstream
    {
        get => _xtideUpstream.Load();
        internal set => _xtideUpstream.Update(_ => value);
    }

    /// <summary>ROM folders in search order. Imported files override the official set.</summary>
    public IReadOnlyList<string> GetSearchPaths()
    {
        string?[] roots = [paths.UserRomsDir, GetOfficialSet() is { } set ? OfficialSetDir(set.Tag) : null];
        return [.. roots.OfType<string>().Where(Directory.Exists)];
    }

    /// <returns>The copy of a ROM that 86Box would load, or null.</returns>
    public string? FindFile(string relativePath) =>
        GetSearchPaths().Select(root => Path.Combine(root, relativePath)).FirstOrDefault(File.Exists);

    /// <summary>The synced set for the installed 86Box, or the newest one when there is no exact match.</summary>
    public RomSetManifest? GetOfficialSet()
    {
        var sets = SyncedTags().Select(ReadManifest).OfType<RomSetManifest>().ToList();
        var emulatorTag = emulators.GetInstalled(BackendCatalog.Box86)?.Tag;
        return sets.FirstOrDefault(s => s.Tag == emulatorTag) ?? sets.MaxBy(s => TagVersion.TryParse(s.Tag));
    }

    public RomProfile GetProfile(string id) =>
        Profiles.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new AuthentixException($"Unknown ROM profile '{id}'. Choose from: {string.Join(", ", Profiles.Select(p => p.Id))}.");

    public IReadOnlyList<RomProfileReport> EvaluateAll() => [.. Profiles.Select(Evaluate)];

    public RomProfileReport Evaluate(string profileId) => Evaluate(GetProfile(profileId));

    public RomProfileReport Evaluate(RomProfile profile)
    {
        if (profile.Kind == RomProfileKind.OfficialSet)
        {
            return EvaluateOfficialSet(profile);
        }

        var latestXtide = Math.Max(profile.BaselineRevision ?? 0, XtideUpstream?.Revision ?? 0);
        var files = profile.Files.Select(file =>
        {
            var path = FindFile(file.Path);
            return path is null ? new RomFileReport(file.Path, RomStatus.Missing, "Not found")
                : profile.Kind == RomProfileKind.Xtide ? EvaluateXtide(file, path, latestXtide)
                : EvaluateChecksum(file, path);
        }).ToList();
        return new RomProfileReport(profile, Worst(files), Summarize(files), files);
    }

    internal string OfficialSetDir(string tag) => Path.Combine(paths.OfficialRomsDir, TagVersion.ToFolderName(tag));

    internal RomSetManifest? ReadManifest(string tag)
    {
        var path = Path.Combine(OfficialSetDir(tag), ManifestName);
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), CoreJson.Default.RomSetManifest);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }
    }

    private IEnumerable<string> SyncedTags() =>
        Directory.Exists(paths.OfficialRomsDir)
            ? Directory.EnumerateDirectories(paths.OfficialRomsDir).Select(d => Path.GetFileName(d)!)
            : [];

    private RomProfileReport EvaluateOfficialSet(RomProfile profile)
    {
        if (GetOfficialSet() is not { } set)
        {
            return new RomProfileReport(profile, RomStatus.Missing, "Not downloaded", []);
        }

        var root = OfficialSetDir(set.Tag);
        var damaged = set.Files
            .Select(file => Path.Combine(root, file.Path) is var path && File.Exists(path)
                ? EvaluateChecksum(file, path)
                : new RomFileReport(file.Path, RomStatus.Missing, "Not found"))
            .Where(r => r.Status != RomStatus.Valid)
            .ToList();
        if (damaged.Count > 0)
        {
            return new RomProfileReport(profile, Worst(damaged), $"{set.Tag}: {damaged.Count} damaged. Sync again.", damaged);
        }

        var emulatorTag = emulators.GetInstalled(BackendCatalog.Box86)?.Tag;
        if (TagVersion.TryParse(set.Tag) is { } have && TagVersion.TryParse(emulatorTag) is { } want
            && have.CompareTo(want) < 0)
        {
            return new RomProfileReport(profile, RomStatus.Outdated, $"{set.Tag} is behind 86Box {emulatorTag}", []);
        }

        return new RomProfileReport(profile, RomStatus.Valid, $"{set.Tag}, {set.Files.Count:N0} files", []);
    }

    private static RomFileReport EvaluateChecksum(RomFile file, string path)
    {
        var actual = RomHasher.Compute(path);
        return file.Matches(actual) ? new RomFileReport(file.Path, RomStatus.Valid, "Checksum matches")
            : file.IsSuperseded(actual) ? new RomFileReport(file.Path, RomStatus.Outdated, "An older version")
            : new RomFileReport(file.Path, RomStatus.Mismatched, $"Unknown checksum (CRC32 {actual.Crc32})");
    }

    private static RomFileReport EvaluateXtide(RomFile file, string path, int latestRevision)
    {
        return XtideRom.TryIdentify(path) switch
        {
            null => new RomFileReport(file.Path, RomStatus.Mismatched, "Not an XTIDE Universal BIOS image"),
            { IsConfigured: false } rom => new RomFileReport(
                file.Path, RomStatus.Mismatched, $"{rom.Version} must be saved with XTIDECFG first"),
            { Revision: var revision } rom when (revision ?? 0) < latestRevision => new RomFileReport(
                file.Path, RomStatus.Outdated, $"{rom.Version}; r{latestRevision} is available"),
            var rom => new RomFileReport(file.Path, RomStatus.Valid, rom.Version),
        };
    }

    private static RomStatus Worst(IReadOnlyList<RomFileReport> files) =>
        files.Count == 0 ? RomStatus.Valid : files.Max(f => f.Status);

    private static string Summarize(IReadOnlyList<RomFileReport> files) =>
        files.FirstOrDefault(f => f.Status == Worst(files)) is { Status: not RomStatus.Valid } worst
            ? $"{files.Count(f => f.Status == worst.Status)} of {files.Count} {worst.Status.ToString().ToLowerInvariant()}: {worst.Detail}"
            : $"{files.Count} of {files.Count} valid";
}
