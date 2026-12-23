namespace Authentix.Core.Roms;

public enum RomStatus
{
    Valid,
    Outdated,
    Mismatched,
    Missing,
}

public enum RomProfileKind
{
    Checksum,
    Xtide,
    OfficialSet,
}

public sealed record RomFingerprint(long Size, string Sha256, string Crc32);

/// <param name="Path">Relative to a ROM root, with forward slashes, as 86Box expects it.</param>
/// <param name="Superseded">Older genuine versions, reported as outdated instead of mismatched.</param>
public sealed record RomFile(
    string Path, long Size, string Sha256, string Crc32, IReadOnlyList<RomFingerprint>? Superseded = null)
{
    public bool Matches(RomFingerprint f) => f.Size == Size && Same(f.Sha256, Sha256) && Same(f.Crc32, Crc32);

    public bool IsSuperseded(RomFingerprint f) =>
        Superseded?.Any(s => s.Size == f.Size && Same(s.Sha256, f.Sha256) && Same(s.Crc32, f.Crc32)) == true;

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}

/// <param name="BaselineRevision">XTIDE only: the oldest revision considered current.</param>
public sealed record RomProfile(
    string Id,
    string Name,
    RomProfileKind Kind,
    string Description,
    IReadOnlyList<RomFile> Files,
    int? BaselineRevision = null);

public sealed record RomProfileDocument(int SchemaVersion, IReadOnlyList<RomProfile> Profiles);

public sealed record RomFileReport(string Path, RomStatus Status, string Detail);

public sealed record RomProfileReport(
    RomProfile Profile, RomStatus Status, string Summary, IReadOnlyList<RomFileReport> Files)
{
    public bool BlocksLaunch => Status is RomStatus.Missing or RomStatus.Mismatched;
}

/// <summary>Hashes recorded when an official ROM set was synced.</summary>
public sealed record RomSetManifest(int SchemaVersion, string Tag, DateTimeOffset SyncedAt, IReadOnlyList<RomFile> Files);

/// <summary>The newest XTIDE revision seen upstream.</summary>
public sealed record XtideUpstream(int Revision, DateTimeOffset CheckedAt);
