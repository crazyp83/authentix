using System.Net;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.GitHub;
using Authentix.Core.Platform;

namespace Authentix.Core.Tests;

/// <summary>Uses release JSON captured from the live GitHub API (author fields and notes removed).</summary>
public sealed class AssetSelectorTests
{
    [Theory]
    [InlineData("86box", "win-x64", "86Box-Windows-64-b9001.zip")]
    [InlineData("86box", "win-arm64", "86Box-NDR-Windows-ARM64-b9001.zip")]
    [InlineData("86box", "linux-x64", "86Box-Linux-x86_64-b9001.AppImage")]
    [InlineData("86box", "linux-arm64", "86Box-NDR-Linux-arm64-b9001.AppImage")]
    [InlineData("dosbox-staging", "win-x64", "dosbox-staging-windows-x64-v0.83.1.zip")]
    [InlineData("dosbox-staging", "linux-x64", "dosbox-staging-linux-x86_64-v0.83.1.tar.xz")]
    [InlineData("dosbox-x", "win-x64", "dosbox-x-vsbuild-win64-2026.12.01-portable.zip")]
    [InlineData("dosbox-x", "win-arm64", "dosbox-x-vsbuild-arm64-2026.12.01-portable.zip")]
    [InlineData("geardox", "win-x64", "Geardox-1.0.0-desktop-windows-x64.zip")]
    [InlineData("geardox", "win-arm64", "Geardox-1.0.0-desktop-windows-arm64.zip")]
    [InlineData("geardox", "linux-x64", "Geardox-1.0.0-desktop-ubuntu24.04-x64.zip")]
    [InlineData("geardox", "linux-arm64", "Geardox-1.0.0-desktop-ubuntu24.04-arm64.zip")]
    public async Task Selects_the_official_asset(string backend, string rid, string expected)
    {
        var asset = AssetSelector.Select(BackendCatalog.Get(backend), new HostPlatform(rid), await LoadAsync(backend));

        Assert.Equal(expected, asset.Name);
        Assert.Equal(64, asset.Sha256?.Length);
    }

    [Theory]
    [InlineData("22.04", "24.04")]
    [InlineData("24.04", "24.04")]
    [InlineData("25.10", "24.04")]
    [InlineData("26.04", "26.04")]
    [InlineData("28.04", "26.04")]
    public async Task Selects_the_newest_compatible_ubuntu_build(string host, string expected)
    {
        var asset = AssetSelector.Select(
            BackendCatalog.Get("geardox"), new HostPlatform("linux-x64", Version.Parse(host)), await LoadAsync("geardox"));

        Assert.Equal($"Geardox-1.0.0-desktop-ubuntu{expected}-x64.zip", asset.Name);
    }

    [Theory]
    [InlineData("dosbox-staging", "win-arm64")]
    [InlineData("dosbox-staging", "linux-arm64")]
    [InlineData("dosbox-x", "linux-x64")]
    public async Task Reports_architectures_without_a_build(string backend, string rid)
    {
        var release = await LoadAsync(backend);
        var error = Assert.Throws<AuthentixException>(
            () => AssetSelector.Select(BackendCatalog.Get(backend), new HostPlatform(rid), release));

        Assert.Contains(rid, error.Message);
    }

    [Fact]
    public void Excludes_pcem() => Assert.Throws<AuthentixException>(() => BackendCatalog.Get("pcem"));

    [Fact]
    public async Task Rom_releases_have_no_assets_but_do_have_a_zipball()
    {
        using var context = new TestContext();
        context.Http.RespondFixture("https://api.github.com/repos/86Box/roms/releases/latest", "86box-roms-latest.json");

        var release = await new GitHubReleaseClient(new HttpClient(context.Http)).GetLatestAsync("86Box/roms");

        Assert.Empty(release.Assets);
        Assert.Equal("https://api.github.com/repos/86Box/roms/zipball/v6.0", release.ZipballUrl);
    }

    private static async Task<GitHubRelease> LoadAsync(string backend)
    {
        using var http = new FakeHttp();
        var repository = BackendCatalog.Get(backend).Repository!;
        http.RespondFixture($"https://api.github.com/repos/{repository}/releases/latest", $"{backend}-latest.json");
        return await new GitHubReleaseClient(new HttpClient(http)).GetLatestAsync(repository);
    }
}

public sealed class GitHubReleaseClientTests
{
    private const string Url = "https://api.github.com/repos/o/r/releases/latest";

    [Fact]
    public async Task Sends_a_user_agent()
    {
        using var context = new TestContext();
        context.Http.RespondFixture("https://api.github.com/repos/86Box/roms/releases/latest", "86box-roms-latest.json");

        await context.Services.RomSync.FindReleaseAsync();

        Assert.StartsWith("Authentix/", Assert.Single(context.Http.Requests).Headers.UserAgent.ToString());
    }

    [Theory]
    [InlineData("secret", "Bearer secret")]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    public async Task Sends_the_token_only_when_set(string? token, string? expected)
    {
        using var http = new FakeHttp();
        http.RespondFixture(Url, "86box-latest.json");

        await new GitHubReleaseClient(new HttpClient(http), token).GetLatestAsync("o/r");

        Assert.Equal(expected, http.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task Explains_rate_limits()
    {
        using var http = new FakeHttp();
        http.Respond(Url, () => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Headers = { { "X-RateLimit-Remaining", "0" }, { "X-RateLimit-Reset", "1800000000" } },
        });

        var error = await Assert.ThrowsAsync<AuthentixException>(
            () => new GitHubReleaseClient(new HttpClient(http)).GetLatestAsync("o/r"));

        Assert.Contains("rate limit", error.Message);
        Assert.Contains("GITHUB_TOKEN", error.Message);
    }

    [Fact]
    public async Task Reports_a_rejected_token()
    {
        using var http = new FakeHttp();
        http.Respond(Url, () => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var error = await Assert.ThrowsAsync<AuthentixException>(
            () => new GitHubReleaseClient(new HttpClient(http), "bad-token").GetLatestAsync("o/r"));

        Assert.DoesNotContain("bad-token", error.Message);
    }

    [Fact]
    public async Task Returns_null_for_an_unknown_tag()
    {
        using var http = new FakeHttp();
        Assert.Null(await new GitHubReleaseClient(new HttpClient(http)).GetByTagAsync("o/r", "v1"));
    }
}
