using System.Runtime.InteropServices;
using Authentix.Core.Common;

namespace Authentix.Core.Platform;

public sealed record HostPlatform(string Rid, Version? UbuntuVersion = null)
{
    public const string WinX64 = "win-x64";
    public const string WinArm64 = "win-arm64";
    public const string LinuxX64 = "linux-x64";
    public const string LinuxArm64 = "linux-arm64";

    public static IReadOnlyList<string> SupportedRids { get; } = [WinX64, WinArm64, LinuxX64, LinuxArm64];

    public bool IsWindows => Rid.StartsWith("win-", StringComparison.Ordinal);

    /// <summary>
    /// Uses the OS architecture, so an x64 build running under emulation on Windows ARM64 still installs
    /// native ARM64 emulators.
    /// </summary>
    public static HostPlatform Detect()
    {
        var os = OperatingSystem.IsWindows() ? "win"
            : OperatingSystem.IsLinux() ? "linux"
            : throw Unsupported(RuntimeInformation.OSDescription);
        return new HostPlatform(
            ToRid(os, RuntimeInformation.OSArchitecture),
            OperatingSystem.IsLinux() && File.Exists("/etc/os-release")
                ? ParseUbuntuVersion(File.ReadAllLines("/etc/os-release"))
                : null);
    }

    public static string ToRid(string os, Architecture architecture) => architecture switch
    {
        Architecture.X64 => $"{os}-x64",
        Architecture.Arm64 => $"{os}-arm64",
        _ => throw Unsupported($"{os} {architecture}"),
    };

    public static Version? ParseUbuntuVersion(IEnumerable<string> osRelease)
    {
        var values = osRelease
            .Select(line => line.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim().Trim('"', '\''));
        return values.GetValueOrDefault("ID") == "ubuntu"
            && Version.TryParse(values.GetValueOrDefault("VERSION_ID"), out var version)
                ? version
                : null;
    }

    private static AuthentixException Unsupported(string what) =>
        new($"{what} is not supported. Authentix runs on {string.Join(", ", SupportedRids)}.");
}
