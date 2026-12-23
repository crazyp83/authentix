using Authentix.Core.Common;

namespace Authentix.Core.Roms;

/// <summary>
/// The only places ROM files may be downloaded from. This is deliberately not configurable: copyrighted
/// community ROM packs must be supplied by the user.
/// </summary>
public static class RomSourcePolicy
{
    private static readonly (string Host, string PathPrefix)[] Allowed =
    [
        ("api.github.com", "/repos/86Box/roms/zipball/"),
        ("codeload.github.com", "/86Box/roms/legacy.zip/"),
        ("www.xtideuniversalbios.org", "/binaries/"),
    ];

    public static bool IsAllowed(Uri uri) =>
        uri.IsAbsoluteUri
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && Allowed.Any(a => uri.Host == a.Host && uri.AbsolutePath.StartsWith(a.PathPrefix, StringComparison.Ordinal));

    public static void EnsureLocalImport(string path)
    {
        if (path.Contains("://", StringComparison.Ordinal))
        {
            throw new AuthentixException(
                "ROMs can only be imported from files on this computer. Authentix does not download ROM packs.");
        }
    }
}
