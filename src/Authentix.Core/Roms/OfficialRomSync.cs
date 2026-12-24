using System.Text.Json;
using Authentix.Core.Archives;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.GitHub;

namespace Authentix.Core.Roms;

/// <param name="Warning">Set when the ROM set does not exactly match the installed 86Box.</param>
public sealed record RomSyncResult(string Tag, int FileCount, bool AlreadyCurrent, string? Warning);

/// <summary>
/// Downloads the official 86Box/roms release. Those releases have no assets, so the source archive is used.
/// </summary>
public sealed class OfficialRomSync(
    AppPaths paths,
    EmulatorManager emulators,
    RomLibrary library,
    GitHubReleaseClient github,
    FileDownloader downloader,
    SafeArchiveExtractor extractor)
{
    public const string Repository = "86Box/roms";

    public async Task<(GitHubRelease Release, string? Warning)> FindReleaseAsync(CancellationToken ct = default)
    {
        if (emulators.GetInstalled(BackendCatalog.Box86)?.Tag is not { } emulatorTag)
        {
            return (await github.GetLatestAsync(Repository, ct).ConfigureAwait(false),
                "86Box is not installed, so the latest ROM set was chosen.");
        }

        if (await github.GetByTagAsync(Repository, emulatorTag, ct).ConfigureAwait(false) is { } exact)
        {
            return (exact, null);
        }

        var emulatorVersion = TagVersion.TryParse(emulatorTag);
        var best = (await github.ListAsync(Repository, ct).ConfigureAwait(false))
            .Select(r => (Release: r, Version: TagVersion.TryParse(r.TagName)))
            .Where(r => r.Version is not null && r.Version.CompareTo(emulatorVersion) <= 0)
            .MaxBy(r => r.Version)
            .Release
            ?? throw new AuthentixException($"{Repository} has no ROM set for 86Box {emulatorTag}.");
        return (best, $"There is no ROM set for 86Box {emulatorTag} yet. Using {best.TagName}; some machines may be missing.");
    }

    public async Task<RomSyncResult> SyncAsync(
        bool force = false, IProgress<OperationProgress>? progress = null, CancellationToken ct = default)
    {
        progress?.Report(new OperationProgress("Checking GitHub"));
        var (release, warning) = await FindReleaseAsync(ct).ConfigureAwait(false);
        var destination = library.OfficialSetDir(release.TagName);
        if (!force && library.ReadManifest(release.TagName) is { } existing && IsIntact(destination, existing))
        {
            return new RomSyncResult(existing.Tag, existing.Files.Count, AlreadyCurrent: true, warning);
        }

        var zipball = release.ZipballUrl
            ?? throw new AuthentixException($"{Repository} {release.TagName} has no source archive.");
        using var staging = paths.CreateStaging();
        var archive = Path.Combine(staging.FullPath, "roms.zip");
        await downloader.DownloadAsync(
            new Uri(zipball), archive, isAllowed: RomSourcePolicy.IsAllowed, progress: progress, ct: ct)
            .ConfigureAwait(false);

        progress?.Report(new OperationProgress("Extracting"));
        var content = Path.Combine(staging.FullPath, "content");
        await extractor.ExtractAsync(archive, content, stripTopLevel: true, ct).ConfigureAwait(false);

        progress?.Report(new OperationProgress("Recording checksums"));
        var files = new List<RomFile>();
        foreach (var path in Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(content, path).Replace('\\', '/');
            if (RomCategories.IsRomPath(relative))
            {
                var hash = RomHasher.Compute(path);
                files.Add(new RomFile(relative, hash.Size, hash.Sha256, hash.Crc32));
            }
        }

        if (files.Count == 0)
        {
            throw new AuthentixException($"The {release.TagName} archive contains no ROM files. Its layout may have changed.");
        }

        var manifest = new RomSetManifest(1, release.TagName, DateTimeOffset.UtcNow, files);
        await File.WriteAllTextAsync(
            Path.Combine(content, RomLibrary.ManifestName),
            JsonSerializer.Serialize(manifest, CoreJson.Default.RomSetManifest), ct).ConfigureAwait(false);
        staging.Promote(content, destination);
        return new RomSyncResult(release.TagName, files.Count, AlreadyCurrent: false, warning);
    }

    private static bool IsIntact(string root, RomSetManifest manifest) =>
        manifest.Files.All(f => Path.Combine(root, f.Path) is var path
            && File.Exists(path) && f.Matches(RomHasher.Compute(path)));
}
