namespace Authentix.Core.GitHub;

public sealed record GitHubRelease(
    string TagName,
    string? Name,
    bool Prerelease,
    DateTimeOffset? PublishedAt,
    string? ZipballUrl,
    IReadOnlyList<GitHubAsset> Assets);

/// <param name="Digest">For example <c>sha256:535d…</c>. GitHub omits it on older assets.</param>
public sealed record GitHubAsset(string Name, long Size, string? Digest, string BrowserDownloadUrl)
{
    public string? Sha256 =>
        Digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true ? Digest[7..] : null;
}
