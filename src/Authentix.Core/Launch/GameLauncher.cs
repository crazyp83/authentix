using System.ComponentModel;
using System.Diagnostics;
using Authentix.Core.Common;

namespace Authentix.Core.Launch;

/// <summary>A running emulator. It keeps running if Authentix closes.</summary>
public sealed class RunningGame(Process process) : IDisposable
{
    public int ProcessId { get; } = process.Id;

    public async Task<int> WaitForExitAsync(CancellationToken ct = default)
    {
        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        return process.ExitCode;
    }

    public void Dispose() => process.Dispose();
}

public sealed class GameLauncher
{
    // Every exec keeps the process id, so the emulator can still be tracked. A new session and closed streams
    // stop it from dying with the terminal or blocking a script that captures our output.
    private const string DetachScript = "exec setsid \"$@\" </dev/null >/dev/null 2>&1";

    /// <param name="detached">False ties the emulator to this console, so Ctrl+C reaches it.</param>
    public RunningGame Start(LaunchPlan plan, bool detached = true)
    {
        var useShell = detached && OperatingSystem.IsLinux();
        var info = new ProcessStartInfo(useShell ? "/bin/sh" : plan.FileName)
        {
            UseShellExecute = false,
            WorkingDirectory = plan.WorkingDirectory,
        };
        foreach (var argument in useShell ? ["-c", DetachScript, "sh", plan.FileName, .. plan.Arguments] : plan.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in plan.Environment)
        {
            info.Environment[name] = value;
        }

        try
        {
            return new RunningGame(Process.Start(info)
                ?? throw new AuthentixException($"{plan.Backend.Name} did not start."));
        }
        catch (Win32Exception e)
        {
            throw new AuthentixException($"{plan.Backend.Name} could not start: {e.Message}", e);
        }
    }
}
