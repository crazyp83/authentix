using System.CommandLine;
using Authentix.Core;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.Launch;
using Authentix.Core.Library;
using Authentix.Core.Roms;

namespace Authentix.Cli;

public sealed class CliApp(TextWriter output, TextWriter error, Func<string?, AuthentixServices> createServices)
{
    private readonly Option<string?> _dataDir = new("--data-dir")
    {
        Description = $"Data folder. Defaults to ${AppPaths.DataDirVariable} or the user profile.",
        Recursive = true,
    };

    public async Task<int> RunAsync(IReadOnlyList<string> args)
    {
        var root = new RootCommand("Launches MS-DOS and Windows 98 games in managed emulators.")
        {
            _dataDir, LaunchCommand(), GamesCommand(), BackendsCommand(), RomsCommand(), LaunchBoxCommand(),
        };
        try
        {
            return await root.Parse(args).InvokeAsync(new InvocationConfiguration
            {
                Output = output,
                Error = error,
                EnableDefaultExceptionHandler = false,
            });
        }
        catch (BackendNotInstalledException e)
        {
            error.WriteLine($"error: {e.Message} Run: authentix backends install {e.BackendId}");
            return 1;
        }
        catch (Exception e) when (e is AuthentixException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"error: {e.Message}");
            return 1;
        }
        catch (OperationCanceledException)
        {
            error.WriteLine("Canceled.");
            return 130;
        }
    }

    private Command LaunchCommand()
    {
        var id = new Argument<string>("game-id") { Description = "Game id from 'games list'." };
        var wait = new Option<bool>("--wait") { Description = "Wait for the emulator and return its exit code. Use this from LaunchBox." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Print the emulator command without running it." };
        var force = new Option<bool>("--force") { Description = "Launch even if required ROMs are missing or mismatched." };
        return Command("launch", "Start a game.", [id, wait, dryRun, force], async (services, parse, ct) =>
        {
            var plan = services.Planner.Plan(services.Games.Get(parse.GetRequiredValue(id)), parse.GetValue(force));
            foreach (var warning in plan.Warnings)
            {
                error.WriteLine($"warning: {warning}");
            }

            if (parse.GetValue(dryRun))
            {
                output.WriteLine(string.Join(' ', plan.Arguments.Prepend(plan.FileName).Select(Quote)));
                return 0;
            }

            var waiting = parse.GetValue(wait);
            using var game = services.Launcher.Start(plan, detached: !waiting);
            if (waiting)
            {
                return await game.WaitForExitAsync(ct);
            }

            output.WriteLine($"Started {plan.Backend.Name} (process {game.ProcessId}).");
            return 0;
        });
    }

    private Command GamesCommand()
    {
        var title = new Argument<string>("title");
        var platform = new Option<string>("--platform") { Description = "msdos or windows98.", DefaultValueFactory = _ => "msdos" };
        platform.AcceptOnlyFromAmong("msdos", "windows98");
        var backend = new Option<string>("--backend") { Description = "Backend id, or auto.", DefaultValueFactory = _ => BackendCatalog.Auto };
        var executable = new Option<string?>("--exe") { Description = "Game program, disk image or folder." };
        var config = new Option<string?>("--config") { Description = "86Box .cfg (or its folder), or DOSBox .conf." };
        var romProfile = new Option<string?>("--rom-profile") { Description = "ROM profile that must be valid before launch." };
        var fullscreen = new Option<bool>("--fullscreen");
        var newId = new Option<string?>("--id") { Description = "Game id. Defaults to one made from the title." };
        var id = new Argument<string>("game-id");

        return new Command("games", "Manage the game library.")
        {
            Command("list", "List games.", [], (services, _) =>
            {
                WriteTable(["ID", "TITLE", "PLATFORM", "BACKEND"], services.Games.List()
                    .Select(g => new[] { g.Id, g.Title, g.Platform.DisplayName(), g.Backend }));
                return 0;
            }),
            Command("add", "Add a game.", [title, platform, backend, executable, config, romProfile, fullscreen, newId], (services, parse) =>
            {
                var game = services.Games.Add(new NewGame(
                    parse.GetRequiredValue(title),
                    parse.GetValue(platform) == "windows98" ? GamePlatform.Windows98 : GamePlatform.MsDos,
                    parse.GetValue(backend), parse.GetValue(executable), parse.GetValue(config),
                    parse.GetValue(romProfile), parse.GetValue(fullscreen), parse.GetValue(newId)));
                output.WriteLine(game.Id);
                return 0;
            }),
            Command("remove", "Remove a game from the library. Its files are kept.", [id], (services, parse) =>
            {
                services.Games.Remove(parse.GetRequiredValue(id));
                return 0;
            }),
        };
    }

    private Command BackendsCommand()
    {
        var id = new Argument<string>("backend") { Description = "Backend id from 'backends list'." };
        var force = new Option<bool>("--force") { Description = "Reinstall even if it is current." };
        return new Command("backends", "Manage emulators.")
        {
            Command("list", "List emulators and what is installed.", [], (services, _) =>
            {
                output.WriteLine($"This computer: {services.Host.Rid}");
                WriteTable(["ID", "NAME", "INSTALLED", "PLATFORMS"], BackendCatalog.All.Select(b => new[]
                {
                    b.Id,
                    b.Name,
                    services.Emulators.GetInstalled(b.Id)?.Version
                        ?? (!b.IsInstallable ? "manual only" : b.Supports(services.Host) ? "no" : "no build for this computer"),
                    string.Join(", ", b.Platforms.Select(p => p.DisplayName())),
                }));
                return 0;
            }),
            Command("install", "Install the latest official release from GitHub.", [id, force], async (services, parse, ct) =>
            {
                var installed = await services.Emulators.InstallAsync(
                    parse.GetRequiredValue(id), parse.GetValue(force), new ConsoleProgress(error), ct);
                output.WriteLine($"{BackendCatalog.Get(installed.Backend).Name} {installed.Version} ({installed.Rid}) is installed.");
                return 0;
            }),
        };
    }

    private Command RomsCommand()
    {
        var details = new Option<bool>("--files") { Description = "Also list each file." };
        var sources = new Argument<string[]>("path") { Description = "Files, folders or .zip archives.", Arity = ArgumentArity.OneOrMore };
        var overwrite = new Option<bool>("--overwrite") { Description = "Replace existing files that differ." };
        var force = new Option<bool>("--force") { Description = "Download again even if the set is intact." };
        var download = new Option<bool>("--download") { Description = "Download the newest images and XTIDECFG for configuration." };
        return new Command("roms", "Manage ROMs.")
        {
            Command("status", "Validate ROM profiles.", [details], (services, parse) =>
            {
                var reports = services.Roms.EvaluateAll();
                WriteTable(["PROFILE", "STATUS", "DETAIL"], reports
                    .SelectMany(r => new[] { new[] { r.Profile.Id, r.Status.ToString(), r.Summary } }
                        .Concat(parse.GetValue(details)
                            ? r.Files.Select(f => new[] { "  " + f.Path, f.Status.ToString(), f.Detail })
                            : [])));
                return 0;
            }),
            Command("import", "Import ROMs you own.", [sources, overwrite], async (services, parse, ct) =>
            {
                var items = await services.RomImport.ImportAsync(parse.GetRequiredValue(sources), parse.GetValue(overwrite), ct);
                WriteTable(["RESULT", "FILE", "PLACED AT", "DETAIL"], items.Select(i =>
                    new[] { i.Outcome.ToString(), i.Source, i.Destination ?? "-", i.Detail }));
                return items.Any(i => i.Outcome is RomImportOutcome.Imported or RomImportOutcome.AlreadyPresent) ? 0 : 1;
            }),
            Command("sync-86box", "Download the official ROM set that matches the installed 86Box.", [force], async (services, parse, ct) =>
            {
                var result = await services.RomSync.SyncAsync(parse.GetValue(force), new ConsoleProgress(error), ct);
                if (result.Warning is not null)
                {
                    error.WriteLine($"warning: {result.Warning}");
                }

                output.WriteLine($"86Box ROM set {result.Tag} {(result.AlreadyCurrent ? "is already current" : "is installed")} ({result.FileCount} files).");
                return 0;
            }),
            Command("xtide-update", "Check for a newer XTIDE Universal BIOS (GPLv2).", [download], async (services, parse, ct) =>
            {
                var revision = await services.Xtide.CheckAsync(ct);
                output.WriteLine($"Latest XTIDE Universal BIOS: r{revision}");
                output.WriteLine($"Installed: {services.Roms.Evaluate(RomProfileCatalog.Xtide).Summary}");
                if (parse.GetValue(download))
                {
                    var folder = await services.Xtide.StageAsync(revision, ct);
                    output.WriteLine($"Downloaded to {folder}");
                    output.WriteLine("Configure an image with XTIDECFG.COM, then run: authentix roms import <image>");
                }

                return 0;
            }),
        };
    }

    private Command LaunchBoxCommand()
    {
        var id = new Argument<string?>("game-id") { Description = "Export one game. Defaults to all.", Arity = ArgumentArity.ZeroOrOne };
        var format = new Option<string>("--format") { Description = "text or json.", DefaultValueFactory = _ => "text" };
        format.AcceptOnlyFromAmong("text", "json");
        var cliPath = new Option<string?>("--cli-path") { Description = "Path to authentix as LaunchBox will see it." };
        return new Command("launchbox", "LaunchBox integration.")
        {
            Command("export", "Print the LaunchBox settings for each game.", [id, format, cliPath], (services, parse) =>
            {
                var games = parse.GetValue(id) is { } one ? [services.Games.Get(one)] : services.Games.List();
                var path = parse.GetValue(cliPath) ?? LaunchBoxExporter.DefaultCliPath();
                var entries = games.Select(g => services.LaunchBox.Export(g, path)).ToList();
                if (parse.GetValue(format) == "json")
                {
                    output.WriteLine(LaunchBoxExporter.ToJson(entries));
                    return 0;
                }

                foreach (var entry in entries)
                {
                    output.WriteLine($"Title:                    {entry.Title}");
                    output.WriteLine($"Platform:                 {entry.Platform}");
                    output.WriteLine($"Application Path:         {entry.ApplicationPath}");
                    output.WriteLine($"Command-Line Parameters:  {entry.CommandLine}");
                    output.WriteLine();
                }

                return 0;
            }),
        };
    }

    private Command Command(
        string name, string description, IEnumerable<Symbol> symbols, Func<AuthentixServices, ParseResult, int> run) =>
        Command(name, description, symbols, (services, parse, _) => Task.FromResult(run(services, parse)));

    private Command Command(
        string name,
        string description,
        IEnumerable<Symbol> symbols,
        Func<AuthentixServices, ParseResult, CancellationToken, Task<int>> run)
    {
        var command = new Command(name, description);
        foreach (var symbol in symbols)
        {
            if (symbol is Argument argument)
            {
                command.Add(argument);
            }
            else
            {
                command.Add((Option)symbol);
            }
        }

        command.SetAction(async (parse, ct) =>
        {
            using var services = createServices(parse.GetValue(_dataDir));
            return await run(services, parse, ct);
        });
        return command;
    }

    private void WriteTable(string[] headers, IEnumerable<string[]> rows)
    {
        var all = rows.Prepend(headers).ToList();
        var widths = headers.Select((_, column) => all.Max(row => row[column].Length)).ToArray();
        foreach (var row in all)
        {
            output.WriteLine(string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd());
        }
    }

    private static string Quote(string value) => value.Contains(' ') ? $"\"{value}\"" : value;
}
