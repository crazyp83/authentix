using System.Text.Json;
using Authentix.Core.Common;

namespace Authentix.Core.Library;

/// <summary>Values for a LaunchBox game entry's Application Path and Command-Line Parameters fields.</summary>
public sealed record LaunchBoxEntry(string Id, string Title, string Platform, string ApplicationPath, string CommandLine);

public sealed class LaunchBoxExporter(AppPaths paths)
{
    /// <summary>LaunchBox tracks a game while its process runs, so exported commands always wait.</summary>
    public LaunchBoxEntry Export(GameProfile game, string cliPath)
    {
        var dataDir = paths.IsDefault ? "" : $" --data-dir {Quote(paths.DataDir)}";
        return new LaunchBoxEntry(
            game.Id,
            game.Title,
            game.Platform == GamePlatform.MsDos ? "MS-DOS" : "Windows",
            cliPath,
            $"launch {game.Id} --wait{dataDir}");
    }

    public static string ToJson(IReadOnlyList<LaunchBoxEntry> entries) =>
        JsonSerializer.Serialize(entries, CoreJson.Default.IReadOnlyListLaunchBoxEntry);

    public static string ToCommand(LaunchBoxEntry entry) => $"{Quote(entry.ApplicationPath)} {entry.CommandLine}";

    /// <summary>The CLI that ships next to the running program.</summary>
    public static string DefaultCliPath() =>
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "authentix.exe" : "authentix");

    private static string Quote(string value) => $"\"{value}\"";
}
