using System.Net.Http.Headers;
using Authentix.Core.Archives;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.GitHub;
using Authentix.Core.Launch;
using Authentix.Core.Library;
using Authentix.Core.Platform;
using Authentix.Core.Roms;

namespace Authentix.Core;

/// <summary>The services shared by the CLI and the desktop app.</summary>
public sealed class AuthentixServices : IDisposable
{
    private readonly HttpClient _http;

    /// <param name="handler">Replaces the network in tests.</param>
    public AuthentixServices(string? dataDir = null, HostPlatform? host = null, HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        var version = typeof(AuthentixServices).Assembly.GetName().Version?.ToString(3) ?? "0";
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Authentix", version));
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://github.com/crazyp83/authentix)"));

        Paths = new AppPaths(dataDir);
        Host = host ?? HostPlatform.Detect();
        var github = new GitHubReleaseClient(_http, Environment.GetEnvironmentVariable(GitHubReleaseClient.TokenVariable));
        var downloader = new FileDownloader(_http);
        var extractor = new SafeArchiveExtractor();
        Emulators = new EmulatorManager(Paths, Host, github, downloader, extractor);
        Roms = new RomLibrary(Paths, Emulators);
        RomImport = new RomImportService(Paths, Roms, extractor);
        RomSync = new OfficialRomSync(Paths, Emulators, Roms, github, downloader, extractor);
        Xtide = new XtideUpdateService(_http, Paths, Roms, downloader);
        Games = new GameLibrary(Paths, Roms);
        LaunchBox = new LaunchBoxExporter(Paths);
        Planner = new LaunchPlanner(Host, Emulators, Roms);
    }

    public AppPaths Paths { get; }

    public HostPlatform Host { get; }

    public EmulatorManager Emulators { get; }

    public RomLibrary Roms { get; }

    public RomImportService RomImport { get; }

    public OfficialRomSync RomSync { get; }

    public XtideUpdateService Xtide { get; }

    public GameLibrary Games { get; }

    public LaunchBoxExporter LaunchBox { get; }

    public LaunchPlanner Planner { get; }

    public GameLauncher Launcher { get; } = new();

    public void Dispose() => _http.Dispose();
}
