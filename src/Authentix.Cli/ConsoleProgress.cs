using Authentix.Core.Common;

namespace Authentix.Cli;

/// <summary>Writes a line per stage and per 10%, which stays readable in logs.</summary>
internal sealed class ConsoleProgress(TextWriter writer) : IProgress<OperationProgress>
{
    private string? _last;

    public void Report(OperationProgress value)
    {
        var line = value.Fraction is { } fraction ? $"{value.Stage} {(int)(fraction * 10) * 10}%" : value.Stage;
        if (line != _last)
        {
            _last = line;
            writer.WriteLine(line);
        }
    }
}
