using System.Text;
using Authentix.Core.Common;
using Authentix.Core.Roms;

namespace Authentix.Core.Tests;

public sealed class RomTests : IDisposable
{
    private static readonly byte[] Bios = Encoding.ASCII.GetBytes("current bios");
    private static readonly byte[] OldBios = Encoding.ASCII.GetBytes("older bios");

    private readonly TestContext _context = new();
    private readonly RomLibrary _library;
    private readonly RomImportService _import;

    public RomTests()
    {
        var services = _context.Services;
        _library = new RomLibrary(services.Paths, services.Emulators,
        [
            new RomProfile("test", "Test", RomProfileKind.Checksum, "", [ToRomFile("machines/pc/bios.bin", Bios, OldBios)]),
            new RomProfile("xtide", "XTIDE", RomProfileKind.Xtide, "", [ToRomFile("hdd/xtide/ide_at.bin", [0])], 631),
        ]);
        _import = new RomImportService(services.Paths, _library, new());
    }

    [Fact]
    public void Computes_known_checksums()
    {
        var hash = RomHasher.Compute(new MemoryStream("123456789"u8.ToArray()));

        Assert.Equal("cbf43926", hash.Crc32);
        Assert.Equal("15e2b0d3c33891ebb0f1ef609ec419420c20e320ce94c65fbc8c3312448eb225", hash.Sha256);
        Assert.Equal(9, hash.Size);
    }

    [Fact]
    public async Task Reports_missing_then_valid()
    {
        Assert.Equal(RomStatus.Missing, _library.Evaluate("test").Status);

        var item = Assert.Single(await _import.ImportAsync([_context.Write("renamed.rom", Bios)]));

        Assert.Equal(RomImportOutcome.Imported, item.Outcome);
        Assert.Equal("machines/pc/bios.bin", item.Destination);
        Assert.Equal(RomStatus.Valid, _library.Evaluate("test").Status);
    }

    [Fact]
    public async Task Reports_an_older_version_as_outdated()
    {
        await _import.ImportAsync([_context.Write("bios.bin", OldBios)]);

        Assert.Equal(RomStatus.Outdated, _library.Evaluate("test").Status);
        Assert.False(_library.Evaluate("test").BlocksLaunch);
    }

    [Fact]
    public async Task Reports_an_unknown_checksum_as_mismatched()
    {
        await _import.ImportAsync([_context.Write("bios.bin", "corrupt")]);

        var report = _library.Evaluate("test");
        Assert.Equal(RomStatus.Mismatched, report.Status);
        Assert.True(report.BlocksLaunch);
    }

    [Fact]
    public async Task A_verified_rom_replaces_a_mismatched_one_but_not_the_reverse()
    {
        await _import.ImportAsync([_context.Write("bad/bios.bin", "corrupt")]);
        await _import.ImportAsync([_context.Write("good/bios.bin", Bios)]);
        Assert.Equal(RomStatus.Valid, _library.Evaluate("test").Status);

        var item = Assert.Single(await _import.ImportAsync([_context.Write("bad/bios.bin", "corrupt")]));
        Assert.Equal(RomImportOutcome.Conflict, item.Outcome);
        Assert.Equal(RomStatus.Valid, _library.Evaluate("test").Status);

        await _import.ImportAsync([_context.Write("bad/bios.bin", "corrupt")], overwrite: true);
        Assert.Equal(RomStatus.Mismatched, _library.Evaluate("test").Status);
    }

    [Fact]
    public async Task Imports_a_folder_and_keeps_its_structure()
    {
        _context.Write("roms/machines/other/a.bin", "a");
        _context.Write("roms/video/b.bin", "b");
        _context.Write("roms/readme.txt", "text");
        var folder = Path.GetDirectoryName(_context.Write("roms/mystery.bin", "m"))!;

        var items = await _import.ImportAsync([folder]);

        Assert.True(File.Exists(_context.DataPath("roms", "user", "machines", "other", "a.bin")));
        Assert.True(File.Exists(_context.DataPath("roms", "user", "video", "b.bin")));
        Assert.Equal(RomImportOutcome.Skipped, items.Single(i => i.Source.EndsWith("readme.txt")).Outcome);
        var mystery = items.Single(i => i.Source.EndsWith("mystery.bin"));
        Assert.Equal(RomImportOutcome.Unrecognized, mystery.Outcome);
        Assert.StartsWith("unsorted/", mystery.Destination);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    public async Task Imports_a_category_folder_chosen_directly(string suffix)
    {
        var file = _context.Write("machines/other/a.bin", "a");

        var item = Assert.Single(await _import.ImportAsync([Path.GetDirectoryName(Path.GetDirectoryName(file)) + suffix]));

        Assert.Equal("machines/other/a.bin", item.Destination);
    }

    [Fact]
    public async Task Imports_a_zip()
    {
        var zip = _context.Write("pack.zip", TestContext.Zip(("pack/machines/pc/x.bin", Bios), ("notes.txt", [1])));

        var items = await _import.ImportAsync([zip]);

        Assert.Equal(RomStatus.Valid, _library.Evaluate("test").Status);
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public async Task Rejects_a_malicious_zip_without_importing_anything()
    {
        var zip = _context.Write("pack.zip", TestContext.Zip(("bios.bin", Bios), ("../../escape.bin", [1])));

        await Assert.ThrowsAsync<AuthentixException>(() => _import.ImportAsync([zip]));

        Assert.Equal(RomStatus.Missing, _library.Evaluate("test").Status);
        Assert.False(File.Exists(_context.DataPath("escape.bin")));
    }

    [Theory]
    [InlineData("https://example.com/pack.zip")]
    [InlineData("ftp://example.com/pack.zip")]
    public async Task Never_imports_from_a_url(string url)
    {
        await Assert.ThrowsAsync<AuthentixException>(() => _import.ImportAsync([url]));
        Assert.Empty(_context.Http.Requests);
    }

    [Fact]
    public async Task Reimporting_is_a_no_op()
    {
        var file = _context.Write("bios.bin", Bios);
        await _import.ImportAsync([file]);
        Assert.Equal(RomImportOutcome.AlreadyPresent, Assert.Single(await _import.ImportAsync([file])).Outcome);
    }

    [Theory]
    [InlineData("r639 (2026-12-21)", 639, "r639")]
    [InlineData("v1.1.5 (11/28/10)", null, "v1.1.5")]
    public void Identifies_xtide_versions(string embedded, int? revision, string version)
    {
        var rom = XtideRom.TryIdentify(TestContext.XtideImage(embedded));
        Assert.Equal(new XtideRom(revision, version, IsConfigured: true), rom);
    }

    [Fact]
    public void Does_not_identify_other_option_roms() => Assert.Null(XtideRom.TryIdentify([0x55, 0xAA, 2, 0, 0, 0]));

    [Fact]
    public void Detects_an_unconfigured_xtide_image() =>
        Assert.False(XtideRom.TryIdentify(TestContext.XtideImage(configured: false))!.IsConfigured);

    [Theory]
    [InlineData("r631 (2025-02-01)", RomStatus.Valid)]
    [InlineData("r624 (2023-02-27)", RomStatus.Outdated)]
    [InlineData("v1.1.5 (11/28/10)", RomStatus.Outdated)]
    public async Task Validates_xtide_by_revision(string version, RomStatus expected)
    {
        await _import.ImportAsync([_context.Write("IDE_AT.BIN", TestContext.XtideImage(version))]);
        Assert.Equal(expected, _library.Evaluate("xtide").Status);
    }

    [Fact]
    public async Task An_unconfigured_xtide_image_does_not_replace_a_working_one()
    {
        await _import.ImportAsync([_context.Write("a/ide_at.bin", TestContext.XtideImage())]);

        var item = Assert.Single(await _import.ImportAsync(
            [_context.Write("b/ide_at.bin", TestContext.XtideImage("r639 (2026-12-21)", configured: false))]));

        Assert.Equal(RomImportOutcome.Skipped, item.Outcome);
        Assert.Contains("XTIDECFG", item.Detail);
        Assert.Equal(RomStatus.Valid, _library.Evaluate("xtide").Status);
    }

    [Fact]
    public async Task A_newer_xtide_image_upgrades_and_an_older_one_does_not_downgrade()
    {
        await _import.ImportAsync([_context.Write("a/ide_at.bin", TestContext.XtideImage())]);

        var newer = await _import.ImportAsync([_context.Write("b/ide_at.bin", TestContext.XtideImage("r639 (2026-12-21)"))]);
        var older = await _import.ImportAsync([_context.Write("c/ide_at.bin", TestContext.XtideImage("r624 (2023-02-27)"))]);

        Assert.Equal(RomImportOutcome.Imported, newer[0].Outcome);
        Assert.Equal(RomImportOutcome.Conflict, older[0].Outcome);
    }

    [Fact]
    public void Built_in_profiles_are_well_formed()
    {
        Assert.All(RomProfileCatalog.BuiltIn.SelectMany(p => p.Files), file =>
        {
            Assert.True(RomCategories.IsRomPath(file.Path), file.Path);
            Assert.Matches("^[0-9a-f]{64}$", file.Sha256);
            Assert.Matches("^[0-9a-f]{8}$", file.Crc32);
            Assert.True(file.Size > 0);
        });
        Assert.Contains(RomProfileCatalog.BuiltIn, p => p.Id == RomProfileCatalog.Xtide && p.BaselineRevision == 631);
        Assert.Contains(RomProfileCatalog.BuiltIn, p => p.Id == RomProfileCatalog.OfficialSet);
    }

    private static RomFile ToRomFile(string path, byte[] content, params byte[][] superseded)
    {
        var hash = RomHasher.Compute(new MemoryStream(content));
        return new RomFile(path, hash.Size, hash.Sha256, hash.Crc32,
            [.. superseded.Select(s => RomHasher.Compute(new MemoryStream(s)))]);
    }

    public void Dispose() => _context.Dispose();
}
