using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Authentix.Core.Common;

namespace Authentix.Core.GitHub;

public sealed class GitHubReleaseClient(HttpClient http, string? token = null)
{
    public const string TokenVariable = "GITHUB_TOKEN";

    private static readonly Uri ApiRoot = new("https://api.github.com/");

    public async Task<GitHubRelease> GetLatestAsync(string repository, CancellationToken ct = default) =>
        await GetAsync($"repos/{repository}/releases/latest", GitHubJson.Default.GitHubRelease, ct).ConfigureAwait(false)
        ?? throw new AuthentixException($"{repository} has no published release.");

    /// <returns>Null when the repository has no release for <paramref name="tag"/>.</returns>
    public Task<GitHubRelease?> GetByTagAsync(string repository, string tag, CancellationToken ct = default) =>
        GetAsync($"repos/{repository}/releases/tags/{Uri.EscapeDataString(tag)}", GitHubJson.Default.GitHubRelease, ct);

    public async Task<IReadOnlyList<GitHubRelease>> ListAsync(string repository, CancellationToken ct = default) =>
        await GetAsync($"repos/{repository}/releases?per_page=100", GitHubJson.Default.ListGitHubRelease, ct)
            .ConfigureAwait(false) ?? [];

    private async Task<T?> GetAsync<T>(string path, JsonTypeInfo<T> typeInfo, CancellationToken ct)
        where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ApiRoot, path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        }

        try
        {
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            ThrowIfFailed(response);
            return await response.Content.ReadFromJsonAsync(typeInfo, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new AuthentixException($"Could not reach GitHub: {e.Message}", e);
        }
        catch (JsonException e)
        {
            throw new AuthentixException("GitHub returned a response that could not be read.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new AuthentixException("GitHub did not respond in time.", e);
        }
    }

    private void ThrowIfFailed(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new AuthentixException($"GitHub rejected {TokenVariable}. Update it or unset it.");
        }

        var limited = response.StatusCode == HttpStatusCode.TooManyRequests
            || (response.StatusCode == HttpStatusCode.Forbidden
                && (Header(response, "X-RateLimit-Remaining") == "0" || response.Headers.RetryAfter is not null));
        if (!limited)
        {
            throw new AuthentixException($"GitHub returned {(int)response.StatusCode} {response.ReasonPhrase}.");
        }

        var reset = long.TryParse(
            Header(response, "X-RateLimit-Reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                ? $" It resets at {DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime():HH:mm}."
                : "";
        var hint = string.IsNullOrWhiteSpace(token) ? $" Set {TokenVariable} for a higher limit." : "";
        throw new AuthentixException($"GitHub's API rate limit was reached.{reset}{hint}");
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;
}
