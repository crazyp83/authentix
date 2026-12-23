using System.Text.RegularExpressions;

namespace Authentix.Core.Common;

/// <summary>A release tag such as <c>v6.0</c>, <c>v6.0-beta</c> or <c>dosbox-x-v2026.12.01</c>.</summary>
public sealed partial record TagVersion(string Tag, Version Number, string? PreRelease) : IComparable<TagVersion>
{
    /// <summary>The tag without its prefix, safe to use as a folder name.</summary>
    public static string ToFolderName(string tag)
    {
        var match = Pattern().Match(tag);
        var name = match.Success ? match.Value.TrimStart('v') : tag;
        name = UnsafeCharacters().Replace(name, "_").Trim('.');
        return name.Length > 0 ? name : throw new AuthentixException($"Release tag '{tag}' is not usable.");
    }

    public static TagVersion? TryParse(string? tag)
    {
        var match = Pattern().Match(tag ?? "");
        return match.Success && Version.TryParse(match.Groups["number"].Value, out var number)
            ? new TagVersion(tag!, number, match.Groups["pre"] is { Success: true } pre ? pre.Value : null)
            : null;
    }

    public int CompareTo(TagVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var byNumber = Normalize(Number).CompareTo(Normalize(other.Number));
        if (byNumber != 0)
        {
            return byNumber;
        }

        return (PreRelease, other.PreRelease) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            var (a, b) => string.CompareOrdinal(a, b),
        };
    }

    // Version treats 6.0 as older than 6.0.0 because missing parts are -1.
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    // Date-only tags such as 20220701 have no dot and are deliberately not versions.
    [GeneratedRegex(@"v?(?<number>\d+(\.\d+){1,3})(-(?<pre>[0-9A-Za-z.]+))?$")]
    private static partial Regex Pattern();

    [GeneratedRegex(@"[^0-9A-Za-z._-]")]
    private static partial Regex UnsafeCharacters();
}
