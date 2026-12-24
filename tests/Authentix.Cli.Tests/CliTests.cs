using System.Net;
using System.Text.Json;
using Authentix.Core;
using Authentix.Core.Platform;

namespace Authentix.Cli.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "authentix-cli-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;

    public CliTests()
    {
        Directory.CreateDirectory(_root);
        _game = Path.Combine(_root, "my games", "keen.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(_game)!);
        File.WriteAllText(_game, "MZ");
    }

    [Theory]
    [InlineData("launch")]
    [InlineData("backends", "install")]
    [InlineData("roms", "import")]
    [InlineData("nonsense")]
    [InlineData("games", "add", "X", "--platform", "amiga")]
    [InlineData("launchbox", "export", "--format", "yaml")]
    public async Task Invalid_usage_fails_with_an_explanation(params string[] args)
    {
        var (exit, _, error) = await RunAsync(args);
        Assert.NotEqual(0, exit);
        Assert.NotEmpty(error);
    }

    [Fact]
    public async Task Help_lists_every_command()
    {
        var (exit, output, _) = await RunAsync("--help");
        Assert.Equal(0, exit);
        Assert.All(new[] { "launch", "games", "backends", "roms", "launchbox" }, c => Assert.Contains(c, output));
    }

    [Fact]
    public async Task Backends_list_shows_support_for_this_machine()
    {
        var (exit, output, _) = await RunAsync("backends", "list");

        Assert.Equal(0, exit);
        Assert.Contains("linux-arm64", output);
        Assert.Matches(@"dosbox-staging\s+DOSBox Staging\s+no build", output);
        Assert.Matches(@"86box\s+86Box\s+no\s", output);
        Assert.Matches(@"scummvm\s+ScummVM\s+manual only", output);
    }

    [Theory]
    [InlineData("pcem", "Unknown backend")]
    [InlineData("dosbox-staging", "linux-arm64")]
    public async Task Backends_install_explains_failures(string backend, string expected)
    {
        var (exit, _, error) = await RunAsync("backends", "install", backend);
        Assert.Equal(1, exit);
        Assert.Contains(expected, error);
    }

    [Fact]
    public async Task Games_can_be_added_listed_and_removed()
    {
        var (_, id, _) = await RunAsync("games", "add", "My Game", "--exe", _game, "--fullscreen");
        Assert.Equal("my-game", id.Trim());
        Assert.Contains("My Game", (await RunAsync("games", "list")).Output);

        Assert.Equal(0, (await RunAsync("games", "remove", "my-game")).Exit);
        Assert.DoesNotContain("My Game", (await RunAsync("games", "list")).Output);
    }

    [Fact]
    public async Task Launch_reports_unknown_games_and_missing_backends()
    {
        Assert.Contains("no game", (await RunAsync("launch", "nope", "--wait")).Error);

        await RunAsync("games", "add", "My Game", "--exe", _game);
        var (exit, _, error) = await RunAsync("launch", "my-game");
        Assert.Equal(1, exit);
        Assert.Contains("backends install geardox", error);
    }

    [Fact]
    public async Task Roms_status_lists_profiles()
    {
        var (exit, output, _) = await RunAsync("roms", "status", "--files");
        Assert.Equal(0, exit);
        Assert.Matches(@"86box-official\s+Missing", output);
        Assert.Contains("hdd/xtide/ide_at.bin", output);
    }

    [Fact]
    public async Task Roms_import_accepts_several_paths_and_refuses_urls()
    {
        Directory.CreateDirectory(Path.Combine(_root, "machines", "pc"));
        File.WriteAllText(Path.Combine(_root, "machines", "pc", "bios.bin"), "rom");
        File.WriteAllText(Path.Combine(_root, "other.bin"), "other");

        var (exit, output, _) = await RunAsync(
            "roms", "import", Path.Combine(_root, "machines"), Path.Combine(_root, "other.bin"));
        Assert.Equal(0, exit);
        Assert.Contains("machines/pc/bios.bin", output);
        Assert.Contains("Unrecognized", output);

        Assert.Equal(1, (await RunAsync("roms", "import", "https://example.com/roms.zip")).Exit);
    }

    [Fact]
    public async Task Sync_reports_network_failures_without_a_stack_trace()
    {
        var (exit, _, error) = await RunAsync("roms", "sync-86box");
        Assert.Equal(1, exit);
        Assert.Contains("error:", error);
        Assert.DoesNotContain("   at ", error);
    }

    [Fact]
    public async Task Launchbox_export_writes_text_and_json()
    {
        await RunAsync("games", "add", "My Game", "--exe", _game);

        var text = (await RunAsync("launchbox", "export", "my-game", "--cli-path", @"C:\A\authentix.exe")).Output;
        Assert.Contains(@"C:\A\authentix.exe", text);
        Assert.Contains("launch my-game --wait", text);

        using var json = JsonDocument.Parse((await RunAsync("launchbox", "export", "--format", "json")).Output);
        Assert.Equal("My Game", json.RootElement[0].GetProperty("title").GetString());
    }

    private async Task<(int Exit, string Output, string Error)> RunAsync(params string[] args)
    {
        var (output, error) = (new StringWriter(), new StringWriter());
        var app = new CliApp(output, error, dataDir =>
            new AuthentixServices(dataDir, new HostPlatform(HostPlatform.LinuxArm64), new Offline()));
        var exit = await app.RunAsync([.. args, "--data-dir", Path.Combine(_root, "data")]);
        return (exit, output.ToString(), error.ToString());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}
