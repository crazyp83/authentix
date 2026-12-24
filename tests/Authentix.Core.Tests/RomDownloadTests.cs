using Authentix.Core.Common;
using Authentix.Core.Roms;

namespace Authentix.Core.Tests;

public sealed class RomDownloadTests : IDisposable
{
    private const string Api = "https://api.github.com/repos/86Box/roms/";
    private const string Xtide = "https://www.xtideuniversalbios.org/binaries/";

    private readonly TestContext _context = new();

    private AuthentixServices Services => _context.Services;

    [Fact]
    public async Task Syncs_the_set_that_matches_86box()
    {
        await EmulatorManagerTests.Install86BoxAsync(_context);
        _context.Http.RespondFixture(Api + "releases/tags/v6.0", "86box-roms-latest.json");
        ServeZipball("v6.0");

        var result = await Services.RomSync.SyncAsync();

        Assert.Equal(new RomSyncResult("v6.0", 2, AlreadyCurrent: false, Warning: null), result);
        Assert.True(File.Exists(_context.DataPath("roms", "86box", "6.0", "machines", "pc", "bios.bin")));
        Assert.Equal(RomStatus.Valid, Services.Roms.Evaluate(RomProfileCatalog.OfficialSet).Status);
        Assert.True((await Services.RomSync.SyncAsync()).AlreadyCurrent);
    }

    [Fact]
    public async Task Falls_back_with_a_warning_when_roms_lag_behind()
    {
        // 86Box v3.7.1 was a real release whose newest ROM set is v3.7.
        await EmulatorManagerTests.Install86BoxAsync(_context, "v3.7.1");
        _context.Http.RespondFixture(Api + "releases?per_page=100", "86box-roms-releases.json");
        ServeZipball("v3.7");

        var result = await Services.RomSync.SyncAsync();

        Assert.Equal("v3.7", result.Tag);
        Assert.Contains("v3.7.1", result.Warning);
        Assert.Equal(RomStatus.Outdated, Services.Roms.Evaluate(RomProfileCatalog.OfficialSet).Status);
    }

    [Fact]
    public async Task Uses_the_latest_set_when_86box_is_not_installed()
    {
        ServeLatest();
        Assert.Contains("not installed", (await Services.RomSync.SyncAsync()).Warning);
    }

    [Fact]
    public async Task Detects_and_repairs_a_damaged_set()
    {
        ServeLatest();
        await Services.RomSync.SyncAsync();
        var bios = _context.DataPath("roms", "86box", "6.0", "machines", "pc", "bios.bin");
        File.WriteAllText(bios, "damaged");
        Assert.Equal(RomStatus.Mismatched, Services.Roms.Evaluate(RomProfileCatalog.OfficialSet).Status);

        Assert.False((await Services.RomSync.SyncAsync()).AlreadyCurrent);

        Assert.Equal(RomStatus.Valid, Services.Roms.Evaluate(RomProfileCatalog.OfficialSet).Status);
    }

    [Fact]
    public async Task An_unverified_import_does_not_hide_an_official_rom()
    {
        ServeLatest();
        await Services.RomSync.SyncAsync();
        var file = _context.Write("machines/pc/bios.bin", "different");

        var folder = Path.GetDirectoryName(Path.GetDirectoryName(file))!;
        Assert.Equal(RomImportOutcome.Conflict, Assert.Single(await Services.RomImport.ImportAsync([folder])).Outcome);
        Assert.Equal(RomImportOutcome.Imported,
            Assert.Single(await Services.RomImport.ImportAsync([folder], overwrite: true)).Outcome);
    }

    [Fact]
    public async Task Blocks_a_rom_download_that_redirects_elsewhere()
    {
        ServeLatest(finalUrl: "https://evil.example/roms.zip");
        await Assert.ThrowsAsync<AuthentixException>(() => Services.RomSync.SyncAsync());
        Assert.Equal(RomStatus.Missing, Services.Roms.Evaluate(RomProfileCatalog.OfficialSet).Status);
    }

    [Theory]
    [InlineData("https://api.github.com/repos/86Box/roms/zipball/v6.0", true)]
    [InlineData("https://codeload.github.com/86Box/roms/legacy.zip/refs/tags/v6.0", true)]
    [InlineData("https://www.xtideuniversalbios.org/binaries/r639/ide_at.bin", true)]
    [InlineData("http://www.xtideuniversalbios.org/binaries/r639/ide_at.bin", false)]
    [InlineData("https://api.github.com/repos/someone/roms/zipball/v6.0", false)]
    [InlineData("https://api.github.com/repos/86Box/roms/zipball/../../../someone/roms/zipball/v1", false)]
    [InlineData("https://www.xtideuniversalbios.org.evil.example/binaries/", false)]
    [InlineData("https://archive.org/download/rompack.zip", false)]
    public void Policy_allows_only_official_sources(string url, bool allowed) =>
        Assert.Equal(allowed, RomSourcePolicy.IsAllowed(new Uri(url)));

    [Fact]
    public async Task Xtide_check_makes_older_images_outdated()
    {
        await Services.RomImport.ImportAsync(
            [.. new[] { "ide_xt", "ide_xtp", "ide_at", "ide_386" }.Select(n => _context.Write($"{n}.bin", TestContext.XtideImage()))]);
        Assert.Equal(RomStatus.Valid, Services.Roms.Evaluate(RomProfileCatalog.Xtide).Status);
        _context.Http.Respond(Xtide, """<a href="r9/">r9/</a><a href="r639/">r639/</a><a href="_older-versions/">"""u8.ToArray());

        Assert.Equal(639, await Services.Xtide.CheckAsync());

        Assert.Equal(RomStatus.Outdated, Services.Roms.Evaluate(RomProfileCatalog.Xtide).Status);
    }

    [Fact]
    public async Task Xtide_download_is_staged_and_never_activated()
    {
        ServeXtide(TestContext.XtideImage("r639 (2026-12-21)", configured: false));

        var folder = await Services.Xtide.StageAsync(639);

        Assert.True(File.Exists(Path.Combine(folder, "xtidecfg.com")));
        Assert.Equal(RomStatus.Missing, Services.Roms.Evaluate(RomProfileCatalog.Xtide).Status);
    }

    [Fact]
    public async Task Xtide_download_rejects_other_content()
    {
        ServeXtide("<html>Making sure you're not a bot!</html>"u8.ToArray());
        await Assert.ThrowsAsync<AuthentixException>(() => Services.Xtide.StageAsync(639));
        Assert.False(Directory.Exists(_context.DataPath("roms", "updates", "xtide", "r639")));
    }

    private void ServeXtide(byte[] image)
    {
        foreach (var file in new[] { "ide_xt.bin", "ide_xtp.bin", "ide_at.bin", "ide_386.bin", "xtidecfg.com" })
        {
            _context.Http.Respond($"{Xtide}r639/{file}", image);
        }
    }

    private void ServeLatest(string? finalUrl = null)
    {
        _context.Http.RespondFixture(Api + "releases/latest", "86box-roms-latest.json");
        ServeZipball("v6.0", finalUrl);
    }

    private void ServeZipball(string tag, string? finalUrl = null) => _context.Http.Respond(
        $"{Api}zipball/{tag}",
        TestContext.Zip(
            ("86Box-roms-0a85d91/README.md", [1]),
            ("86Box-roms-0a85d91/machines/pc/bios.bin", [2]),
            ("86Box-roms-0a85d91/video/vga.bin", [3])),
        finalUrl ?? $"https://codeload.github.com/86Box/roms/legacy.zip/refs/tags/{tag}");

    public void Dispose() => _context.Dispose();
}
