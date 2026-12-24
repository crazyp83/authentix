using System.IO.Compression;
using Authentix.Core.Archives;
using Authentix.Core.Common;

namespace Authentix.Core.Tests;

public sealed class SafeArchiveExtractorTests : IDisposable
{
    private readonly TestContext _context = new();

    private string Destination => _context.DataPath("out");

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("a/../../evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("/etc/evil.txt")]
    [InlineData("C:\\evil.txt")]
    [InlineData("C:evil.txt")]
    [InlineData("rom.bin:stream")]
    public async Task Rejects_zip_entries_outside_the_destination(string name)
    {
        var archive = _context.Write("bad.zip", TestContext.Zip((name, "evil"u8.ToArray())));

        await Assert.ThrowsAsync<AuthentixException>(() => new SafeArchiveExtractor().ExtractAsync(archive, Destination));

        Assert.False(File.Exists(_context.DataPath("evil.txt")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Destination));
    }

    [Fact]
    public async Task Strip_top_level_cannot_be_used_to_escape()
    {
        var archive = _context.Write("bad.zip", TestContext.Zip(("root/../../evil.txt", [1])));
        await Assert.ThrowsAsync<AuthentixException>(
            () => new SafeArchiveExtractor().ExtractAsync(archive, Destination, stripTopLevel: true));
    }

    [Fact]
    public async Task Rejects_zip_symlinks()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("link");
            entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var stream = entry.Open();
            stream.Write("/etc"u8);
        }

        var archive = _context.Write("link.zip", buffer.ToArray());
        await Assert.ThrowsAsync<AuthentixException>(() => new SafeArchiveExtractor().ExtractAsync(archive, Destination));
    }

    [Theory]
    [InlineData("traversal.tar.xz")]
    [InlineData("symlink.tar.xz")]
    public async Task Rejects_unsafe_tar_entries(string fixture)
    {
        await Assert.ThrowsAsync<AuthentixException>(
            () => new SafeArchiveExtractor().ExtractAsync(TestContext.Fixture(fixture), Destination));
        Assert.False(File.Exists(_context.DataPath("evil.txt")));
    }

    [Fact]
    public async Task Extracts_tar_xz_with_permissions()
    {
        await new SafeArchiveExtractor().ExtractAsync(TestContext.Fixture("staging-layout.tar.xz"), Destination);

        var program = Path.Combine(Destination, "dosbox-staging-linux-x86_64-0.83.1-8888e", "dosbox");
        Assert.Equal("fake-dosbox", File.ReadAllText(program));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(program).HasFlag(UnixFileMode.UserExecute));
        }
    }

    [Fact]
    public async Task Strips_a_single_top_level_folder()
    {
        var archive = _context.Write("roms.zip", TestContext.Zip(
            ("86Box-roms-0a85d91/", []), ("86Box-roms-0a85d91/machines/a/bios.bin", [1])));

        await new SafeArchiveExtractor().ExtractAsync(archive, Destination, stripTopLevel: true);

        Assert.True(File.Exists(Path.Combine(Destination, "machines", "a", "bios.bin")));
    }

    [Fact]
    public async Task Refuses_to_strip_when_there_are_several_top_level_folders()
    {
        var archive = _context.Write("roms.zip", TestContext.Zip(("a/1", [1]), ("b/2", [2])));
        await Assert.ThrowsAsync<AuthentixException>(
            () => new SafeArchiveExtractor().ExtractAsync(archive, Destination, stripTopLevel: true));
    }

    [Fact]
    public async Task Enforces_size_and_entry_limits()
    {
        var archive = _context.Write("big.zip", TestContext.Zip(("a", new byte[600]), ("b", new byte[600])));

        await Assert.ThrowsAsync<AuthentixException>(
            () => new SafeArchiveExtractor(maxTotalBytes: 1000).ExtractAsync(archive, Destination));
        await Assert.ThrowsAsync<AuthentixException>(
            () => new SafeArchiveExtractor(maxEntries: 1).ExtractAsync(archive, Destination));
    }

    [Fact]
    public async Task Reports_damaged_archives()
    {
        var zip = _context.Write("bad.zip", "not a zip");
        var tar = _context.Write("bad.tar.xz", "not an xz file, but long enough to have a header");

        await Assert.ThrowsAsync<AuthentixException>(() => new SafeArchiveExtractor().ExtractAsync(zip, Destination));
        await Assert.ThrowsAsync<AuthentixException>(() => new SafeArchiveExtractor().ExtractAsync(tar, Destination));
    }

    public void Dispose() => _context.Dispose();
}
