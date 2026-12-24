namespace Authentix.Core.Library;

public enum GamePlatform
{
    MsDos,
    Windows98,
}

/// <param name="Backend">A backend id, or <c>auto</c>.</param>
/// <param name="ExecutablePath">A DOS program, disk image or game folder.</param>
/// <param name="ConfigPath">An 86Box machine (.cfg or its folder) or a DOSBox .conf file.</param>
public sealed record GameProfile(
    string Id,
    string Title,
    GamePlatform Platform,
    string Backend,
    string? ExecutablePath = null,
    string? ConfigPath = null,
    string? RomProfile = null,
    bool Fullscreen = false);

public sealed record GameLibraryDocument(int SchemaVersion, IReadOnlyList<GameProfile> Games)
{
    public static GameLibraryDocument Empty { get; } = new(1, []);
}
