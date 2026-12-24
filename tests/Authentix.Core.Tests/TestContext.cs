using System.IO.Compression;
using System.Net;
using System.Text;
using Authentix.Core.Platform;

namespace Authentix.Core.Tests;

/// <summary>Services in a temporary data folder with a scripted network.</summary>
public sealed class TestContext : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "authentix-tests", Guid.NewGuid().ToString("N"));

    public TestContext(string rid = HostPlatform.LinuxX64, Version? ubuntu = null)
    {
        Directory.CreateDirectory(_root);
        Services = new AuthentixServices(Path.Combine(_root, "data"), new HostPlatform(rid, ubuntu), Http);
    }

    public FakeHttp Http { get; } = new();

    public AuthentixServices Services { get; }

    public string DataPath(params string[] parts) => Path.Combine([Services.Paths.DataDir, .. parts]);

    /// <summary>Creates a file outside the data folder.</summary>
    public string Write(string relativePath, byte[] content)
    {
        var path = Path.Combine(_root, "input", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    public string Write(string relativePath, string content = "x") => Write(relativePath, Encoding.UTF8.GetBytes(content));

    public static byte[] Zip(params (string Name, byte[] Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(content);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>An option ROM with the XTIDE signature and, if configured, a valid checksum.</summary>
    public static byte[] XtideImage(string version = "r631 (2025-02-01)", bool configured = true)
    {
        var image = new byte[configured ? 1024 : 900];
        (image[0], image[1], image[2]) = (0x55, 0xAA, 2);
        Encoding.ASCII.GetBytes("XUB210-=XTIDE Universal BIOS (AT)=-\0" + version + "\0").CopyTo(image, 6);
        if (configured)
        {
            image[^1] = unchecked((byte)-image.Sum(b => b));
        }

        return image;
    }

    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public void Dispose()
    {
        Services.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}

public sealed class FakeHttp : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = [];

    public List<HttpRequestMessage> Requests { get; } = [];

    public void Respond(string url, byte[] content, string? finalUrl = null) => _routes[url] = () =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        if (finalUrl is not null)
        {
            response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalUrl);
        }

        return response;
    };

    public void RespondFixture(string url, string fixture) => Respond(url, File.ReadAllBytes(TestContext.Fixture(fixture)));

    public void Respond(string url, Func<HttpResponseMessage> response) => _routes[url] = response;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var response = _routes.TryGetValue(request.RequestUri!.AbsoluteUri, out var route)
            ? route()
            : new HttpResponseMessage(HttpStatusCode.NotFound);
        response.RequestMessage ??= request;
        return Task.FromResult(response);
    }
}
