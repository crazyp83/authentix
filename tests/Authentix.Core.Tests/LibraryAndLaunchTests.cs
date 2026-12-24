using System.Text.Json;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.Launch;
using Authentix.Core.Library;

namespace Authentix.Core.Tests;

public sealed class LibraryAndLaunchTests : IDisposable
{
    private readonly TestContext _context = new();

    private AuthentixServices Services => _context.Services;

    [Fact]
    public void Saves_games_with_unique_readable_ids()
    {
        var exe = _context.Write("keen.exe");
        var first = Services.Games.Add(new NewGame("Commander Keen: Aliens!", GamePlatform.MsDos, ExecutablePath: exe));
        var second = Services.Games.Add(new NewGame("Commander Keen - Aliens", GamePlatform.MsDos, ExecutablePath: exe));

        Assert.Equal("commander-keen-aliens", first.Id);
        Assert.Equal("commander-keen-aliens-2", second.Id);
        Assert.Equal(first, Services.Games.Get("COMMANDER-KEEN-ALIENS"));
        Assert.Contains("\"msDos\"", File.ReadAllText(Services.Paths.GamesFile), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validates_new_games()
    {
        var exe = _context.Write("game.exe");
        void Fails(NewGame game) => Assert.Throws<AuthentixException>(() => Services.Games.Add(game));

        Fails(new NewGame("", GamePlatform.MsDos, ExecutablePath: exe));
        Fails(new NewGame("No paths", GamePlatform.MsDos));
        Fails(new NewGame("Missing file", GamePlatform.MsDos, ExecutablePath: exe + ".nope"));
        Fails(new NewGame("Unknown backend", GamePlatform.MsDos, "pcem", exe));
        Fails(new NewGame("Wrong platform", GamePlatform.Windows98, BackendCatalog.Geardox, exe));
        Fails(new NewGame("Unknown profile", GamePlatform.MsDos, ExecutablePath: exe, RomProfile: "nope"));
        Fails(new NewGame("Unsafe id", GamePlatform.MsDos, ExecutablePath: exe, Id: "a b\" --x"));
        Assert.Empty(Services.Games.List());
    }

    [Fact]
    public void Removes_games()
    {
        var game = Services.Games.Add(new NewGame("A", GamePlatform.MsDos, ExecutablePath: _context.Write("a.exe")));
        Services.Games.Remove(game.Id);
        Assert.Throws<AuthentixException>(() => Services.Games.Remove(game.Id));
    }

    [Fact]
    public void Does_not_overwrite_a_corrupt_library()
    {
        Directory.CreateDirectory(Services.Paths.DataDir);
        File.WriteAllText(Services.Paths.GamesFile, "{ broken");

        Assert.Throws<AuthentixException>(
            () => Services.Games.Add(new NewGame("A", GamePlatform.MsDos, ExecutablePath: _context.Write("a.exe"))));

        Assert.Equal("{ broken", File.ReadAllText(Services.Paths.GamesFile));
    }

    [Fact]
    public async Task Concurrent_updates_are_not_lost()
    {
        var exe = _context.Write("a.exe");
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(
            () => Services.Games.Add(new NewGame($"Game {i}", GamePlatform.MsDos, ExecutablePath: exe)))));
        Assert.Equal(20, Services.Games.List().Count);
    }

    [Theory]
    [InlineData("win-x64", "game.exe", null, GamePlatform.MsDos, "dosbox-staging")]
    [InlineData("linux-x64", "game.exe", null, GamePlatform.MsDos, "dosbox-staging")]
    [InlineData("win-arm64", "game.exe", null, GamePlatform.MsDos, "dosbox-x")]
    [InlineData("linux-arm64", "game.exe", null, GamePlatform.MsDos, "geardox")]
    [InlineData("win-x64", null, "pc.cfg", GamePlatform.MsDos, "86box")]
    [InlineData("win-x64", null, "pc.cfg", GamePlatform.Windows98, "86box")]
    [InlineData("linux-arm64", null, "pc.cfg", GamePlatform.Windows98, "86box")]
    [InlineData("win-x64", null, "win98.conf", GamePlatform.Windows98, "dosbox-x")]
    public void Auto_selects_a_backend_for_the_machine(
        string rid, string? exe, string? config, GamePlatform platform, string expected)
    {
        using var context = new TestContext(rid);
        var game = Game(platform, exe is null ? null : context.Write(exe), config is null ? null : context.Write(config));
        Assert.Equal(expected, context.Services.Planner.ResolveBackend(game).Id);
    }

    [Fact]
    public void Auto_explains_when_nothing_fits() => Assert.Throws<AuthentixException>(
        () => Services.Planner.ResolveBackend(Game(GamePlatform.Windows98, _context.Write("game.exe"))));

    [Fact]
    public async Task Auto_prefers_an_installed_backend()
    {
        EmulatorManagerTests.ServeRelease(_context, "geardox", "Geardox-1.0.0-desktop-ubuntu24.04-x64.zip",
            TestContext.Zip(("geardox", [1])));
        await Services.Emulators.InstallAsync("geardox");

        Assert.Equal("geardox", Services.Planner.ResolveBackend(Game(GamePlatform.MsDos, _context.Write("game.exe"))).Id);
    }

    [Fact]
    public void Builds_86box_arguments()
    {
        var config = _context.Write("pc.cfg");
        Assert.Equal(
            ["--rompath", "/user", "--rompath", "/official", "--vmname", "A Game", "--fullscreen", "--config", config],
            BackendCommands.Build("86box", Game(GamePlatform.Windows98, config: config, fullscreen: true), ["/user", "/official"]));

        var folder = Path.GetDirectoryName(config)!;
        Assert.Equal(["--vmname", "A Game", "--vmpath", folder],
            BackendCommands.Build("86box", Game(GamePlatform.Windows98, config: folder), []));
    }

    [Fact]
    public void Builds_dosbox_and_geardox_arguments()
    {
        var exe = _context.Write("my game.exe");
        var config = _context.Write("game.conf");
        var game = Game(GamePlatform.MsDos, exe, config, fullscreen: true);

        Assert.Equal(["--conf", config, "--fullscreen", exe], BackendCommands.Build("dosbox-staging", game, []));
        Assert.Equal(["-conf", config, "-fastlaunch", "-nopromptfolder", "-fs", "-exit", exe],
            BackendCommands.Build("dosbox-x", game, []));
        Assert.Equal(["--fullscreen", exe], BackendCommands.Build("geardox", game with { ConfigPath = null }, []));
    }

    [Fact]
    public async Task Required_roms_block_a_launch_unless_ignored()
    {
        await EmulatorManagerTests.Install86BoxAsync(_context);
        var game = Game(GamePlatform.Windows98, config: _context.Write("pc.cfg")) with { RomProfile = "win98-pentium" };

        Assert.Contains("missing", Assert.Throws<AuthentixException>(() => Services.Planner.Plan(game)).Message);

        var plan = Services.Planner.Plan(game, ignoreRomProblems: true);
        Assert.Single(plan.Warnings);
        Assert.EndsWith(".AppImage", plan.FileName);
        Assert.Equal(Path.GetDirectoryName(game.ConfigPath), plan.WorkingDirectory);
    }

    [Fact]
    public void Names_the_backend_that_is_not_installed() => Assert.Equal(
        "dosbox-staging",
        Assert.Throws<BackendNotInstalledException>(
            () => Services.Planner.Plan(Game(GamePlatform.MsDos, _context.Write("game.exe")))).BackendId);

    [Theory]
    [InlineData("KEEN4E.EXE", true)]
    [InlineData("my games/a+b.com", true)]
    [InlineData("boot disk image.img", true)]
    [InlineData("my game.exe", false)]
    [InlineData("averylongname.com", false)]
    [InlineData("a,b.com", false)]
    [InlineData("été.bat", false)]
    public void Rejects_program_names_that_dos_cannot_run(string name, bool accepted)
    {
        var path = _context.Write(name);
        var add = Record.Exception(() => Services.Games.Add(new NewGame("A", GamePlatform.MsDos, ExecutablePath: path)));
        var plan = Assert.ThrowsAny<AuthentixException>(() => Services.Planner.Plan(Game(GamePlatform.MsDos, path)));

        Assert.Equal(accepted, add is null);
        Assert.Equal(accepted, plan is BackendNotInstalledException);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Starts_and_tracks_a_process(bool detached)
    {
        // A missing assembly makes the dotnet host exit with an error code on every platform.
        var plan = new LaunchPlan(BackendCatalog.Get("86box"), Environment.ProcessPath!, ["exec", "missing file.dll"],
            Path.GetTempPath(), new Dictionary<string, string>(), []);
        using var game = new GameLauncher().Start(plan, detached);

        Assert.True(game.ProcessId > 0);
        Assert.NotEqual(0, await game.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task Detached_launch_passes_arguments_unchanged()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var target = Path.Combine(Path.GetDirectoryName(_context.Write("x"))!, "out put $HOME 'q'.txt");
        var plan = new LaunchPlan(BackendCatalog.Get("86box"), "/usr/bin/touch", [target],
            Path.GetTempPath(), new Dictionary<string, string>(), []);
        using var game = new GameLauncher().Start(plan);
        Assert.Equal(0, await game.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void Exports_launchbox_entries_that_wait()
    {
        var entry = Services.LaunchBox.Export(Game(GamePlatform.MsDos), @"C:\Program Files\Authentix\authentix.exe");

        Assert.Equal("MS-DOS", entry.Platform);
        Assert.StartsWith("launch a-game --wait --data-dir \"", entry.CommandLine);
        Assert.StartsWith("\"C:\\Program Files\\Authentix\\authentix.exe\" launch", LaunchBoxExporter.ToCommand(entry));
        using var json = JsonDocument.Parse(LaunchBoxExporter.ToJson([entry]));
        Assert.Equal(entry.CommandLine, json.RootElement[0].GetProperty("commandLine").GetString());
    }

    private static GameProfile Game(
        GamePlatform platform, string? exe = null, string? config = null, bool fullscreen = false) =>
        new("a-game", "A Game", platform, BackendCatalog.Auto, exe, config, Fullscreen: fullscreen);

    public void Dispose() => _context.Dispose();
}
