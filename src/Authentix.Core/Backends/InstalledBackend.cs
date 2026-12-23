namespace Authentix.Core.Backends;

/// <param name="Executable">Relative to the install folder, with forward slashes.</param>
public sealed record InstalledBackend(
    string Backend,
    string Rid,
    string Version,
    string Tag,
    string AssetName,
    string Sha256,
    string Executable,
    DateTimeOffset InstalledAt);

public sealed record InstalledBackendsDocument(int SchemaVersion, IReadOnlyList<InstalledBackend> Installed)
{
    public static InstalledBackendsDocument Empty { get; } = new(1, []);
}
