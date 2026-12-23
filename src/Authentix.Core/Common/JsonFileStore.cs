using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Authentix.Core.Common;

/// <summary>A JSON document that the GUI and CLI can update at the same time without losing changes.</summary>
public sealed class JsonFileStore<T>(string path, JsonTypeInfo<T> typeInfo, Func<T> createDefault)
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    public T Load()
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize(stream, typeInfo) ?? createDefault();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return createDefault();
        }
        catch (JsonException e)
        {
            throw new AuthentixException($"{path} is not valid. Fix or remove it, then try again. ({e.Message})", e);
        }
    }

    public T Update(Func<T, T> change)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fileLock = AcquireLock();
        var updated = change(Load());
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(updated, typeInfo));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }

        return updated;
    }

    private FileStream AcquireLock()
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (waited.Elapsed < LockTimeout)
            {
                Thread.Sleep(25);
            }
            catch (IOException e)
            {
                throw new AuthentixException($"{path} is in use by another process. Try again.", e);
            }
        }
    }
}
