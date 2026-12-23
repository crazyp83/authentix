using System.Formats.Tar;
using System.IO.Compression;
using Authentix.Core.Common;
using SharpCompress.Compressors.Xz;

namespace Authentix.Core.Archives;

/// <summary>Extracts .zip and .tar.xz files, rejecting any archive that tries to write outside its destination.</summary>
public sealed class SafeArchiveExtractor(int maxEntries = 100_000, long maxTotalBytes = 4L << 30)
{
    private const int UnixTypeMask = 0xF000;
    private const int UnixSymlink = 0xA000;

    /// <param name="stripTopLevel">Drops the single root folder that GitHub source archives add.</param>
    public async Task ExtractAsync(
        string archivePath, string destination, bool stripTopLevel = false, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destination);
        var target = new Target(this, destination, stripTopLevel);
        try
        {
            if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                await ExtractZipAsync(archivePath, target, ct).ConfigureAwait(false);
            }
            else if (archivePath.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase))
            {
                await ExtractTarXzAsync(archivePath, target, ct).ConfigureAwait(false);
            }
            else
            {
                throw new AuthentixException($"{Path.GetFileName(archivePath)} is not a supported archive.");
            }
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException
            or SharpCompress.Common.SharpCompressException)
        {
            throw new AuthentixException($"{Path.GetFileName(archivePath)} is damaged: {e.Message}", e);
        }
    }

    /// <summary>Maps an archive entry to a path inside <paramref name="root"/>, or throws.</summary>
    public static string ResolveEntryPath(string root, string entryName)
    {
        var name = entryName.Replace('\\', '/');
        var segments = name.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".").ToArray();
        // ':' covers both drive letters and NTFS alternate data streams.
        if (name.StartsWith('/') || name.Contains(':') || name.Contains('\0') || segments.Contains(".."))
        {
            throw Unsafe(entryName);
        }

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var path = Path.GetFullPath(Path.Combine([fullRoot, .. segments]));
        return path == fullRoot || path.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw Unsafe(entryName);
    }

    private static async Task ExtractZipAsync(string archivePath, Target target, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        foreach (var entry in zip.Entries)
        {
            var mode = entry.ExternalAttributes >> 16;
            if ((mode & UnixTypeMask) == UnixSymlink)
            {
                throw Unsafe(entry.FullName);
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                target.AddDirectory(entry.FullName);
                continue;
            }

            await using var content = entry.Open();
            await target.AddFileAsync(entry.FullName, content, mode, ct).ConfigureAwait(false);
        }
    }

    private static async Task ExtractTarXzAsync(string archivePath, Target target, CancellationToken ct)
    {
        await using var file = File.OpenRead(archivePath);
        await using var xz = new XZStream(file);
        await using var tar = new TarReader(xz);
        while (await tar.GetNextEntryAsync(cancellationToken: ct).ConfigureAwait(false) is { } entry)
        {
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    target.AddDirectory(entry.Name);
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile:
                    await target.AddFileAsync(entry.Name, entry.DataStream ?? Stream.Null, (int)entry.Mode, ct)
                        .ConfigureAwait(false);
                    break;
                case TarEntryType.GlobalExtendedAttributes:
                    break;
                default:
                    throw Unsafe(entry.Name);
            }
        }
    }

    private static AuthentixException Unsafe(string entry) =>
        new($"The archive contains an unsafe entry ('{entry}'), so nothing was installed from it.");

    private sealed class Target(SafeArchiveExtractor limits, string root, bool stripTopLevel)
    {
        private readonly byte[] _buffer = new byte[128 * 1024];
        private int _entries;
        private long _bytes;
        private string? _topLevel;

        public void AddDirectory(string name)
        {
            if (Resolve(name) is { } path)
            {
                Directory.CreateDirectory(path);
            }
        }

        public async Task AddFileAsync(string name, Stream content, int unixMode, CancellationToken ct)
        {
            var path = Resolve(name)
                ?? throw new AuthentixException($"The archive has a file ('{name}') outside its top-level folder.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var output = File.Create(path))
            {
                int read;
                while ((read = await content.ReadAsync(_buffer, ct).ConfigureAwait(false)) > 0)
                {
                    _bytes += read;
                    if (_bytes > limits._maxTotalBytes)
                    {
                        throw TooLarge();
                    }

                    await output.WriteAsync(_buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                }
            }

            if (!OperatingSystem.IsWindows() && (unixMode & 0x1FF) != 0)
            {
                File.SetUnixFileMode(
                    path, (UnixFileMode)(unixMode & 0x1FF) | UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }

        private string? Resolve(string name)
        {
            if (++_entries > limits._maxEntries)
            {
                throw TooLarge();
            }

            var full = ResolveEntryPath(root, name);
            if (!stripTopLevel)
            {
                return full;
            }

            var parts = name.Replace('\\', '/').Split('/', 2);
            _topLevel ??= parts[0];
            if (parts[0] != _topLevel)
            {
                throw new AuthentixException("The archive does not have a single top-level folder.");
            }

            return parts.Length == 2 && parts[1].Length > 0 ? ResolveEntryPath(root, parts[1]) : null;
        }

        private static AuthentixException TooLarge() => new("The archive is too large to extract safely.");
    }

    private readonly int _maxEntries = maxEntries;
    private readonly long _maxTotalBytes = maxTotalBytes;
}
