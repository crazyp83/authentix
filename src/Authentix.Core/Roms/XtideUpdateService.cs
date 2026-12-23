using System.Globalization;
using System.Text.RegularExpressions;
using Authentix.Core.Common;
using Authentix.Core.GitHub;

namespace Authentix.Core.Roms;

/// <summary>
/// Checks for and stages XTIDE Universal BIOS (GPLv2) builds. Upstream images are unusable until XTIDECFG saves
/// them for specific hardware, so a download is never activated automatically.
/// </summary>
public sealed partial class XtideUpdateService(
    HttpClient http, AppPaths paths, RomLibrary library, FileDownloader downloader)
{
    private static readonly Uri Binaries = new("https://www.xtideuniversalbios.org/binaries/");
    private static readonly string[] Files = ["ide_xt.bin", "ide_xtp.bin", "ide_at.bin", "ide_386.bin", "xtidecfg.com"];

    /// <returns>The newest upstream revision, which is also remembered for later status checks.</returns>
    public async Task<int> CheckAsync(CancellationToken ct = default)
    {
        string index;
        try
        {
            index = await http.GetStringAsync(Binaries, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new AuthentixException($"Could not reach xtideuniversalbios.org: {e.Message}", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new AuthentixException("xtideuniversalbios.org did not respond in time.", e);
        }

        var revisions = RevisionLink().Matches(index)
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToList();
        if (revisions.Count == 0)
        {
            throw new AuthentixException("No XTIDE release was found upstream. The site layout may have changed.");
        }

        library.XtideUpstream = new XtideUpstream(revisions.Max(), DateTimeOffset.UtcNow);
        return revisions.Max();
    }

    /// <returns>The folder holding the BIOS images and XTIDECFG.COM.</returns>
    public async Task<string> StageAsync(int revision, CancellationToken ct = default)
    {
        var destination = Path.Combine(paths.XtideUpdatesDir, $"r{revision}");
        using var staging = paths.CreateStaging();
        var content = Path.Combine(staging.FullPath, "content");
        Directory.CreateDirectory(content);
        foreach (var file in Files)
        {
            await downloader.DownloadAsync(
                new Uri(Binaries, $"r{revision}/{file}"), Path.Combine(content, file),
                isAllowed: RomSourcePolicy.IsAllowed, ct: ct).ConfigureAwait(false);
        }

        foreach (var image in Files.Where(f => f.EndsWith(".bin", StringComparison.Ordinal)))
        {
            if (XtideRom.TryIdentify(Path.Combine(content, image)) is null)
            {
                throw new AuthentixException($"The downloaded {image} is not an XTIDE image, so it was discarded.");
            }
        }

        staging.Promote(content, destination);
        return destination;
    }

    [GeneratedRegex("""href="r(\d{1,6})/""")]
    private static partial Regex RevisionLink();
}
