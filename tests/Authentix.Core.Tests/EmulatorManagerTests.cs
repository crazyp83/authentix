using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Authentix.Core.Backends;
using Authentix.Core.Common;

namespace Authentix.Core.Tests;

public sealed class EmulatorManagerTests
{
    /// <summary>Serves a real release, replacing the chosen asset's bytes and published checksum.</summary>
    internal static void ServeRelease(TestContext context, string backend, string asset, byte[] content, string? tag = null)
    {
        var repository = BackendCatalog.Get(backend).Repository;
        var release = JsonNode.Parse(File.ReadAllText(TestContext.Fixture($"{backend}-latest.json")))!;
        release["tag_name"] = tag ?? (string?)release["tag_name"];
        var node = release["assets"]!.AsArray().Single(a => (string?)a!["name"] == asset)!;
        node["digest"] = $"sha256:{Convert.ToHexStringLower(SHA256.HashData(content))}";
        context.Http.Respond(
            $"https://api.github.com/repos/{repository}/releases/latest", System.Text.Encoding.UTF8.GetBytes(release.ToJsonString()));
        context.Http.Respond((string)node["browser_download_url"]!, content);
    }

    internal static async Task<InstalledBackend> Install86BoxAsync(TestContext context, string tag = "v6.0")
    {
        ServeRelease(context, "86box", "86Box-Linux-x86_64-b9001.AppImage", "appimage"u8.ToArray(), tag);
        return await context.Services.Emulators.InstallAsync("86box");
    }

    [Fact]
    public async Task Installs_an_appimage_as_an_executable()
    {
        using var context = new TestContext();
        var installed = await Install86BoxAsync(context);

        var path = context.Services.Emulators.GetExecutablePath(installed);
        Assert.Equal(
            context.DataPath("tools", "86box", "linux-x64", "6.0", "86Box-Linux-x86_64-b9001.AppImage"), path);
        Assert.Equal(installed, context.Services.Emulators.GetInstalled("86box"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute));
        }
    }

    [Fact]
    public async Task Installs_dosbox_staging_from_tar_xz()
    {
        using var context = new TestContext();
        ServeRelease(context, "dosbox-staging", "dosbox-staging-linux-x86_64-v0.83.1.tar.xz",
            File.ReadAllBytes(TestContext.Fixture("staging-layout.tar.xz")));

        var installed = await context.Services.Emulators.InstallAsync("dosbox-staging");

        Assert.Equal("0.83.1", installed.Version);
        Assert.Equal("dosbox-staging-linux-x86_64-0.83.1-8888e/dosbox", installed.Executable);
    }

    [Fact]
    public async Task Prefers_the_standard_dosbox_x_build_over_sdl2()
    {
        using var context = new TestContext("win-x64");
        ServeRelease(context, "dosbox-x", "dosbox-x-vsbuild-win64-2026.12.01-portable.zip", TestContext.Zip(
            ("bin/x64/Release SDL2/dosbox-x.exe", [2]), ("bin/x64/Release/dosbox-x.exe", [1])));

        var installed = await context.Services.Emulators.InstallAsync("dosbox-x");

        Assert.Equal("bin/x64/Release/dosbox-x.exe", installed.Executable);
        Assert.Equal("2026.12.01", installed.Version);
    }

    [Fact]
    public async Task Skips_a_current_install_unless_forced()
    {
        using var context = new TestContext();
        var first = await Install86BoxAsync(context);
        var downloads = context.Http.Requests.Count(r => r.RequestUri!.Host == "github.com");

        Assert.Equal(first, await context.Services.Emulators.InstallAsync("86box"));
        Assert.Equal(downloads, context.Http.Requests.Count(r => r.RequestUri!.Host == "github.com"));

        await context.Services.Emulators.InstallAsync("86box", force: true);
        Assert.Equal(downloads + 1, context.Http.Requests.Count(r => r.RequestUri!.Host == "github.com"));
    }

    [Fact]
    public async Task Keeps_the_working_install_when_an_update_fails()
    {
        using var context = new TestContext();
        var old = await Install86BoxAsync(context, "v5.3");
        ServeRelease(context, "86box", "86Box-Linux-x86_64-b9001.AppImage", [1]);
        context.Http.Respond(
            "https://github.com/86Box/86Box/releases/download/v6.0/86Box-Linux-x86_64-b9001.AppImage", "tampered"u8.ToArray());

        var error = await Assert.ThrowsAsync<AuthentixException>(() => context.Services.Emulators.InstallAsync("86box"));

        Assert.Contains("checksum", error.Message);
        Assert.Equal(old, context.Services.Emulators.GetInstalled("86box"));
        Assert.False(Directory.Exists(context.DataPath("tools", "86box", "linux-x64", "6.0")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(context.DataPath(".staging")));
    }

    [Fact]
    public async Task Rejects_downloads_that_redirect_elsewhere()
    {
        using var context = new TestContext();
        ServeRelease(context, "86box", "86Box-Linux-x86_64-b9001.AppImage", [1]);
        context.Http.Respond(
            "https://github.com/86Box/86Box/releases/download/v6.0/86Box-Linux-x86_64-b9001.AppImage", [1],
            finalUrl: "https://evil.example/86Box.AppImage");

        await Assert.ThrowsAsync<AuthentixException>(() => context.Services.Emulators.InstallAsync("86box"));
    }

    [Fact]
    public async Task Never_sends_requests_for_backends_it_cannot_install()
    {
        using var context = new TestContext();

        await Assert.ThrowsAsync<AuthentixException>(() => context.Services.Emulators.InstallAsync("scummvm"));
        await Assert.ThrowsAsync<AuthentixException>(() => context.Services.Emulators.InstallAsync("dosbox-x"));

        Assert.Empty(context.Http.Requests);
    }

    [Fact]
    public async Task Forgets_an_install_whose_files_were_deleted()
    {
        using var context = new TestContext();
        await Install86BoxAsync(context);
        Directory.Delete(context.DataPath("tools", "86box"), recursive: true);

        Assert.Null(context.Services.Emulators.GetInstalled("86box"));
    }
}
