using Authentix.Core.Common;
using Authentix.Core.GitHub;
using Authentix.Core.Platform;

namespace Authentix.Core.Backends;

public static class AssetSelector
{
    public static void EnsureAvailable(BackendDescriptor backend, HostPlatform host)
    {
        if (!backend.IsInstallable)
        {
            throw new AuthentixException($"{backend.Name} cannot be installed by Authentix. Get it from {backend.Homepage}");
        }

        if (!backend.Supports(host))
        {
            throw new AuthentixException($"{backend.Name} has no official build for {host.Rid}. {backend.Note}".TrimEnd());
        }
    }

    public static GitHubAsset Select(BackendDescriptor backend, HostPlatform host, GitHubRelease release)
    {
        EnsureAvailable(backend, host);
        var candidates = release.Assets
            .Select(asset => (Asset: asset, Match: backend.Builds[host.Rid].Asset.Match(asset.Name)))
            .Where(c => c.Match.Success)
            .Select(c => (c.Asset, Ubuntu: Version.TryParse(c.Match.Groups["ubuntu"].Value, out var v) ? v : null))
            .OrderBy(c => c.Ubuntu)
            .ThenBy(c => c.Asset.Name, StringComparer.Ordinal)
            .ToList();
        if (candidates.Count == 0)
        {
            throw new AuthentixException(
                $"{backend.Name} {release.TagName} has no download for {host.Rid}. Its file names may have changed.");
        }

        if (candidates[0].Ubuntu is null)
        {
            return candidates[^1].Asset;
        }

        // The oldest build needs the oldest glibc, so it is the safest choice on other distributions.
        var compatible = candidates.LastOrDefault(c => host.UbuntuVersion is not null && c.Ubuntu <= host.UbuntuVersion);
        return compatible.Asset ?? candidates[0].Asset;
    }
}
