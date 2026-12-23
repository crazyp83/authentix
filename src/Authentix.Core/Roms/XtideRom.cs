using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Authentix.Core.Roms;

/// <param name="Revision">Null for releases that predate revision numbers, such as v1.1.5.</param>
/// <param name="IsConfigured">False until XTIDECFG has padded the image and written its checksum.</param>
public sealed partial record XtideRom(int? Revision, string Version, bool IsConfigured)
{
    private const int MaxSize = 64 * 1024;

    public static XtideRom? TryIdentify(string path)
    {
        var length = new FileInfo(path).Length;
        return length is > 3 and <= MaxSize ? TryIdentify(File.ReadAllBytes(path)) : null;
    }

    public static XtideRom? TryIdentify(ReadOnlySpan<byte> image)
    {
        if (image.Length is <= 3 or > MaxSize || image[0] != 0x55 || image[1] != 0xAA
            || image.IndexOf("XTIDE Universal BIOS"u8) < 0)
        {
            return null;
        }

        var match = VersionPattern().Match(Encoding.Latin1.GetString(image));
        if (!match.Success)
        {
            return null;
        }

        int? revision = match.Groups["revision"].Success
            ? int.Parse(match.Groups["revision"].Value, CultureInfo.InvariantCulture)
            : null;
        return new XtideRom(revision, match.Groups["version"].Value, HasValidChecksum(image));
    }

    private static bool HasValidChecksum(ReadOnlySpan<byte> image)
    {
        var declared = image[2] * 512;
        if (declared == 0 || declared > image.Length)
        {
            return false;
        }

        byte sum = 0;
        foreach (var b in image[..declared])
        {
            sum = unchecked((byte)(sum + b));
        }

        return sum == 0;
    }

    [GeneratedRegex(@"(?<version>r(?<revision>\d{1,6})|v\d+\.\d+\.\d+) ?\(\d")]
    private static partial Regex VersionPattern();
}
