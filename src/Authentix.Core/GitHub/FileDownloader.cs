using System.Security.Cryptography;
using Authentix.Core.Common;

namespace Authentix.Core.GitHub;

public sealed class FileDownloader(HttpClient http)
{
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    /// <param name="isAllowed">Checked against the requested address and the final one after redirects.</param>
    /// <returns>The lower-case SHA-256 of the downloaded file.</returns>
    public async Task<string> DownloadAsync(
        Uri source,
        string destination,
        string? expectedSha256 = null,
        Func<Uri, bool>? isAllowed = null,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        EnsureAllowed(source, isAllowed);
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(StallTimeout);
        try
        {
            using var response = await http
                .GetAsync(source, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            EnsureAllowed(response.RequestMessage?.RequestUri ?? source, isAllowed);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var input = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using (var output = File.Create(destination))
            {
                var buffer = new byte[128 * 1024];
                long done = 0;
                var lastPercent = -1L;
                int read;
                while ((read = await input.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
                {
                    stall.CancelAfter(StallTimeout);
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                    done += read;
                    var percent = total > 0 ? done * 100 / total.Value : done >> 20;
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress?.Report(new OperationProgress("Downloading", total > 0 ? (double)done / total : null));
                    }
                }
            }

            var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (expectedSha256 is not null && !actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(destination);
                throw new AuthentixException(
                    $"{source.Segments[^1]} does not match its published checksum, so it was discarded. Try again.");
            }

            return actual;
        }
        catch (HttpRequestException e)
        {
            throw new AuthentixException($"Download failed: {e.Message}", e);
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new AuthentixException("The download stalled. Try again.", e);
        }
    }

    private static void EnsureAllowed(Uri uri, Func<Uri, bool>? isAllowed)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || isAllowed?.Invoke(uri) == false)
        {
            throw new AuthentixException($"Downloading from {uri.GetLeftPart(UriPartial.Path)} is not allowed.");
        }
    }
}
