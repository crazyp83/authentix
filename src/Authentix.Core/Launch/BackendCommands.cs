using Authentix.Core.Backends;
using Authentix.Core.Library;

namespace Authentix.Core.Launch;

/// <summary>Builds each emulator's command line. The flags were checked against upstream at the documented versions.</summary>
public static class BackendCommands
{
    /// <returns>Why the backend cannot open this game, or null when it can.</returns>
    public static string? GetProblem(string backendId, GameProfile game)
    {
        var config = Path.GetExtension(game.ConfigPath)?.ToLowerInvariant();
        return backendId switch
        {
            BackendCatalog.Box86 => IsMachine(game.ConfigPath, config)
                ? null
                : "86Box needs a machine: set the config path to its .cfg file or folder.",
            BackendCatalog.DosBoxStaging or BackendCatalog.DosBoxX =>
                game.ConfigPath is not null && config != ".conf" ? "DOSBox needs a .conf file as its config path."
                : game.Platform == GamePlatform.Windows98 && game.ConfigPath is null
                    ? "A Windows 98 game in DOSBox-X needs a .conf file that boots its disk image."
                : null,
            BackendCatalog.Geardox => game.ExecutablePath is null || game.ConfigPath is not null
                ? "Geardox opens a game file or folder and does not use a config path."
                : null,
            _ => "Authentix cannot start this backend yet.",
        };
    }

    public static IReadOnlyList<string> Build(string backendId, GameProfile game, IReadOnlyList<string> romPaths)
    {
        var args = new List<string>();
        switch (backendId)
        {
            case BackendCatalog.Box86:
                foreach (var path in romPaths)
                {
                    args.AddRange(["--rompath", path]);
                }

                args.AddRange(["--vmname", game.Title]);
                AddIf(args, game.Fullscreen, "--fullscreen");
                args.AddRange([Directory.Exists(game.ConfigPath) ? "--vmpath" : "--config", game.ConfigPath!]);
                break;

            case BackendCatalog.DosBoxStaging:
                AddIf(args, game.ConfigPath is not null, "--conf", game.ConfigPath);
                AddIf(args, game.Fullscreen, "--fullscreen");
                AddIf(args, game.ExecutablePath is not null, game.ExecutablePath);
                break;

            case BackendCatalog.DosBoxX:
                AddIf(args, game.ConfigPath is not null, "-conf", game.ConfigPath);
                args.AddRange(["-fastlaunch", "-nopromptfolder"]);
                AddIf(args, game.Fullscreen, "-fs");
                // Without -exit a finished game would leave LaunchBox waiting at a DOS prompt.
                AddIf(args, File.Exists(game.ExecutablePath), "-exit");
                AddIf(args, game.ExecutablePath is not null, game.ExecutablePath);
                break;

            case BackendCatalog.Geardox:
                AddIf(args, game.Fullscreen, "--fullscreen");
                args.Add(game.ExecutablePath!);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(backendId), backendId, null);
        }

        return args;
    }

    private static bool IsMachine(string? path, string? extension) => extension == ".cfg" || Directory.Exists(path);

    private static void AddIf(List<string> args, bool condition, params string?[] values)
    {
        if (condition)
        {
            args.AddRange(values!);
        }
    }
}
