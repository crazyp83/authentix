namespace Authentix.Core.Common;

public sealed class AppPaths
{
    public const string DataDirVariable = "AUTHENTIX_DATA_DIR";

    public AppPaths(string? dataDir = null)
    {
        var configured = FirstNonEmpty(dataDir, Environment.GetEnvironmentVariable(DataDirVariable));
        IsDefault = configured is null;
        DataDir = Path.GetFullPath(configured ?? DefaultDataDir());
    }

    public string DataDir { get; }

    public bool IsDefault { get; }

    public string GamesFile => Path.Combine(DataDir, "games.json");

    public string ToolsDir => Path.Combine(DataDir, "tools");

    public string InstalledFile => Path.Combine(ToolsDir, "installed.json");

    public string RomsDir => Path.Combine(DataDir, "roms");

    public string UserRomsDir => Path.Combine(RomsDir, "user");

    public string OfficialRomsDir => Path.Combine(RomsDir, "86box");

    public string XtideUpdatesDir => Path.Combine(RomsDir, "updates", "xtide");

    public string XtideUpstreamFile => Path.Combine(RomsDir, "xtide-upstream.json");

    public string BackendDir(string backendId, string rid, string version) =>
        Path.Combine(ToolsDir, backendId, rid, version);

    /// <summary>Creates a scratch folder on the data volume, so results can be moved into place atomically.</summary>
    public TempDirectory CreateStaging() => new(Path.Combine(DataDir, ".staging", Guid.NewGuid().ToString("N")));

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static string DefaultDataDir()
    {
        var root = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(root))
        {
            throw new AuthentixException($"No user data folder was found. Set {DataDirVariable}.");
        }

        return Path.Combine(root, "Authentix");
    }
}
