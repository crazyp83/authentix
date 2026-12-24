using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.Library;
using Authentix.Core.Platform;
using Authentix.Core.Roms;

namespace Authentix.Core.Launch;

public sealed class LaunchPlanner(HostPlatform host, EmulatorManager emulators, RomLibrary roms)
{
    private static readonly string[] MsDosOrder =
        [BackendCatalog.DosBoxStaging, BackendCatalog.DosBoxX, BackendCatalog.Geardox, BackendCatalog.Box86];

    private static readonly string[] Windows98Order = [BackendCatalog.Box86, BackendCatalog.DosBoxX];

    /// <summary>Resolves <c>auto</c> to a backend this machine can run, preferring one that is installed.</summary>
    public BackendDescriptor ResolveBackend(GameProfile game)
    {
        if (game.Backend != BackendCatalog.Auto)
        {
            var chosen = BackendCatalog.Get(game.Backend);
            if (chosen.IsInstallable && !chosen.Supports(host))
            {
                throw new AuthentixException($"{chosen.Name} has no official build for {host.Rid}. Use '{BackendCatalog.Auto}' or another backend.");
            }

            return BackendCommands.GetProblem(chosen.Id, game) is { } problem ? throw new AuthentixException(problem) : chosen;
        }

        var candidates = (game.Platform == GamePlatform.MsDos ? MsDosOrder : Windows98Order)
            .Select(BackendCatalog.Get)
            .Where(b => b.Supports(host) && BackendCommands.GetProblem(b.Id, game) is null)
            .ToList();
        return candidates.FirstOrDefault(b => emulators.GetInstalled(b.Id) is not null)
            ?? candidates.FirstOrDefault()
            ?? throw new AuthentixException(game.Platform == GamePlatform.Windows98
                ? $"No backend on {host.Rid} can open this game. Set its config path to an 86Box machine (.cfg)."
                : $"No backend on {host.Rid} can open this game. Check its game and config paths.");
    }

    /// <param name="ignoreRomProblems">Launches even when the required ROM profile is missing or mismatched.</param>
    public LaunchPlan Plan(GameProfile game, bool ignoreRomProblems = false)
    {
        foreach (var path in new[] { game.ExecutablePath, game.ConfigPath })
        {
            if (path is not null && !Path.Exists(path))
            {
                throw new AuthentixException($"{game.Title} was moved or deleted: {path}");
            }
        }

        if (game.Platform == GamePlatform.MsDos && DosFileName.GetProblem(game.ExecutablePath) is { } problem)
        {
            throw new AuthentixException(problem);
        }

        var backend = ResolveBackend(game);
        var installed = emulators.GetInstalled(backend.Id)
            ?? throw new BackendNotInstalledException(backend.Id, backend.Name);

        var warnings = new List<string>();
        if (game.RomProfile is not null && roms.Evaluate(game.RomProfile) is { Status: not RomStatus.Valid } report)
        {
            var message = $"ROM profile '{report.Profile.Name}': {report.Summary}";
            if (report.BlocksLaunch && !ignoreRomProblems)
            {
                throw new AuthentixException(message);
            }

            warnings.Add(message);
        }

        var executable = emulators.GetExecutablePath(installed);
        var environment = new Dictionary<string, string>();
        if (executable.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase) && !File.Exists("/dev/fuse"))
        {
            environment["APPIMAGE_EXTRACT_AND_RUN"] = "1";
        }

        var primary = game.ConfigPath ?? game.ExecutablePath!;
        return new LaunchPlan(
            backend,
            executable,
            BackendCommands.Build(backend.Id, game, roms.GetSearchPaths()),
            Directory.Exists(primary) ? primary : Path.GetDirectoryName(primary)!,
            environment,
            warnings);
    }
}
