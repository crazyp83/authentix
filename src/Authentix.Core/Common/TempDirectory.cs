namespace Authentix.Core.Common;

public sealed class TempDirectory : IDisposable
{
    public TempDirectory(string path)
    {
        FullPath = path;
        Directory.CreateDirectory(path);
    }

    public string FullPath { get; }

    /// <summary>Moves a finished folder to its destination, restoring the previous one if the move fails.</summary>
    public void Promote(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var previous = Path.Combine(FullPath, "previous");
        var hadPrevious = Directory.Exists(destination);
        if (hadPrevious)
        {
            Directory.Move(destination, previous);
        }

        try
        {
            Directory.Move(source, destination);
        }
        catch when (hadPrevious)
        {
            Directory.Move(previous, destination);
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(FullPath, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Leftover scratch data must not turn a finished operation into a failure.
        }
    }
}
