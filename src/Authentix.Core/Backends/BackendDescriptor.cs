using System.Text.RegularExpressions;
using Authentix.Core.Library;
using Authentix.Core.Platform;

namespace Authentix.Core.Backends;

/// <param name="Asset">
/// Matches the release asset. An <c>ubuntu</c> group marks builds that target a specific Ubuntu version.
/// </param>
/// <param name="Executables">Paths inside the install, most preferred first.</param>
public sealed record BackendBuild(Regex Asset, IReadOnlyList<Regex> Executables);

/// <param name="Repository">The official GitHub <c>owner/name</c>, or null when it publishes no builds there.</param>
/// <param name="Builds">Keyed by RID. A missing RID means the project ships no build for it.</param>
public sealed record BackendDescriptor(
    string Id,
    string Name,
    string Homepage,
    string? Repository,
    IReadOnlyList<GamePlatform> Platforms,
    IReadOnlyDictionary<string, BackendBuild> Builds,
    string? Note = null)
{
    public bool IsInstallable => Repository is not null;

    public bool Supports(HostPlatform host) => IsInstallable && Builds.ContainsKey(host.Rid);
}
