using Authentix.Core.Archives;
using Authentix.Core.Common;
using Authentix.Core.GitHub;
using Authentix.Core.Platform;

namespace Authentix.Core.Backends;

public sealed class EmulatorManager(
    AppPaths paths,
    HostPlatform host,
    GitHubReleaseClient github,
    FileDownloader downloader,
    SafeArchiveExtractor extractor)
{
    private readonly JsonFileStore<InstalledBackendsDocument> _store = new(
        paths.InstalledFile, CoreJson.Default.InstalledBackendsDocument, () => InstalledBackendsDocument.Empty);

    /// <summary>The most recent usable install for this machine's architecture, or null.</summary>
    public InstalledBackend? GetInstalled(string backendId) =>
        _store.Load().Installed
            .Where(i => i.Backend == backendId && i.Rid == host.Rid && File.Exists(GetExecutablePath(i)))
            .MaxBy(i => i.InstalledAt);

    public string GetExecutablePath(InstalledBackend installed) =>
        SafeArchiveExtractor.ResolveEntryPath(
            paths.BackendDir(installed.Backend, installed.Rid, installed.Version), installed.Executable);

    /// <summary>Installs the latest official release. Returns the existing install when it is already current.</summary>
    public async Task<InstalledBackend> InstallAsync(
        string backendId,
        bool force = false,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        var backend = BackendCatalog.Get(backendId);
        AssetSelector.EnsureAvailable(backend, host);
        progress?.Report(new OperationProgress("Checking GitHub"));
        var release = await github.GetLatestAsync(backend.Repository!, ct).ConfigureAwait(false);
        var asset = AssetSelector.Select(backend, host, release);
        if (!force && GetInstalled(backend.Id) is { } current && current.Tag == release.TagName)
        {
            return current;
        }

        using var staging = paths.CreateStaging();
        var content = Path.Combine(staging.FullPath, "content");
        Directory.CreateDirectory(content);
        var isAppImage = asset.Name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase);
        var download = SafeArchiveExtractor.ResolveEntryPath(isAppImage ? content : staging.FullPath, asset.Name);
        var sha256 = await downloader.DownloadAsync(
            new Uri(asset.BrowserDownloadUrl), download, asset.Sha256,
            uri => IsGitHubDownload(uri, backend.Repository!), progress, ct).ConfigureAwait(false);

        progress?.Report(new OperationProgress("Installing"));
        if (!isAppImage)
        {
            await extractor.ExtractAsync(download, content, ct: ct).ConfigureAwait(false);
        }

        var executable = FindExecutable(content, backend, host);
        MakeExecutable(Path.Combine(content, executable));

        var installed = new InstalledBackend(
            backend.Id, host.Rid, TagVersion.ToFolderName(release.TagName), release.TagName,
            asset.Name, sha256, executable, DateTimeOffset.UtcNow);
        ct.ThrowIfCancellationRequested();
        staging.Promote(content, paths.BackendDir(installed.Backend, installed.Rid, installed.Version));
        _store.Update(doc => doc with
        {
            Installed =
            [
                .. doc.Installed.Where(i =>
                    (i.Backend, i.Rid, i.Version) != (installed.Backend, installed.Rid, installed.Version)),
                installed,
            ],
        });
        return installed;
    }

    private static bool IsGitHubDownload(Uri uri, string repository) =>
        uri.Host == "github.com"
            ? uri.AbsolutePath.StartsWith($"/{repository}/releases/download/", StringComparison.OrdinalIgnoreCase)
            : uri.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);

    private static string FindExecutable(string root, BackendDescriptor backend, HostPlatform host)
    {
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
        return backend.Builds[host.Rid].Executables
            .Select(pattern => files.FirstOrDefault(pattern.IsMatch))
            .FirstOrDefault(match => match is not null)
            ?? throw new AuthentixException($"The {backend.Name} download does not contain the expected program.");
    }

    private static void MakeExecutable(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, File.GetUnixFileMode(path)
                | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
    }
}
