using System.Text.RegularExpressions;
using Authentix.Core.Common;
using Authentix.Core.Library;
using Authentix.Core.Platform;

namespace Authentix.Core.Backends;

/// <summary>Official emulator projects. Asset rules are explained in docs/ARCHITECTURE.md.</summary>
public static class BackendCatalog
{
    public const string Auto = "auto";
    public const string Box86 = "86box";
    public const string DosBoxStaging = "dosbox-staging";
    public const string DosBoxX = "dosbox-x";
    public const string Geardox = "geardox";
    public const string DosBoxPure = "dosbox-pure";
    public const string ScummVm = "scummvm";

    private static readonly IReadOnlyDictionary<string, BackendBuild> NoBuilds = new Dictionary<string, BackendBuild>();

    public static IReadOnlyList<BackendDescriptor> All { get; } =
    [
        new(Box86, "86Box", "https://86box.net", "86Box/86Box",
            [GamePlatform.MsDos, GamePlatform.Windows98],
            new Dictionary<string, BackendBuild>
            {
                [HostPlatform.WinX64] = Build(@"^86Box-Windows-64-b\d+\.zip$", @"^86Box\.exe$"),
                [HostPlatform.WinArm64] = Build(@"^86Box-NDR-Windows-ARM64-b\d+\.zip$", @"^86Box\.exe$"),
                [HostPlatform.LinuxX64] = Build(@"^86Box-Linux-x86_64-b\d+\.AppImage$", @"^86Box[^/]*\.AppImage$"),
                [HostPlatform.LinuxArm64] = Build(@"^86Box-NDR-Linux-arm64-b\d+\.AppImage$", @"^86Box[^/]*\.AppImage$"),
            },
            "Needs the 86Box ROM set."),

        new(DosBoxStaging, "DOSBox Staging", "https://www.dosbox-staging.org", "dosbox-staging/dosbox-staging",
            [GamePlatform.MsDos],
            new Dictionary<string, BackendBuild>
            {
                [HostPlatform.WinX64] = Build(@"^dosbox-staging-windows-x64-v?[\d.]+\.zip$", @"^([^/]+/)?dosbox\.exe$"),
                [HostPlatform.LinuxX64] = Build(@"^dosbox-staging-linux-x86_64-v?[\d.]+\.tar\.xz$", @"^([^/]+/)?dosbox$"),
            }),

        new(DosBoxX, "DOSBox-X", "https://dosbox-x.com", "joncampbell123/dosbox-x",
            [GamePlatform.MsDos, GamePlatform.Windows98],
            new Dictionary<string, BackendBuild>
            {
                [HostPlatform.WinX64] = Build(
                    @"^dosbox-x-vsbuild-win64-[\d.]+-portable\.zip$",
                    @"^bin/x64/Release/dosbox-x\.exe$", @"(^|/)dosbox-x\.exe$"),
                [HostPlatform.WinArm64] = Build(
                    @"^dosbox-x-vsbuild-arm64-[\d.]+-portable\.zip$",
                    @"^bin/ARM64/Release/dosbox-x\.exe$", @"(^|/)dosbox-x\.exe$"),
            },
            "On Linux it is published through Flatpak and RPM only."),

        new(Geardox, "Geardox", "https://github.com/drhelius/Geardox", "drhelius/Geardox",
            [GamePlatform.MsDos],
            new Dictionary<string, BackendBuild>
            {
                [HostPlatform.WinX64] = Build(@"^Geardox-[\d.]+-desktop-windows-x64\.zip$", @"^Geardox\.exe$"),
                [HostPlatform.WinArm64] = Build(@"^Geardox-[\d.]+-desktop-windows-arm64\.zip$", @"^Geardox\.exe$"),
                [HostPlatform.LinuxX64] = Build(
                    @"^Geardox-[\d.]+-desktop-ubuntu(?<ubuntu>\d+\.\d+)-x64\.zip$", @"^geardox$"),
                [HostPlatform.LinuxArm64] = Build(
                    @"^Geardox-[\d.]+-desktop-ubuntu(?<ubuntu>\d+\.\d+)-arm64\.zip$", @"^geardox$"),
            },
            "On Linux it needs the SDL3 system library."),

        new(DosBoxPure, "DOSBox Pure", "https://codeberg.org/schelling/dosbox-pure", null,
            [GamePlatform.MsDos], NoBuilds, "Optional. No official GitHub builds; install it from its own site."),

        new(ScummVm, "ScummVM", "https://www.scummvm.org/downloads/", null,
            [GamePlatform.MsDos], NoBuilds, "Optional. No official GitHub builds; install it from its own site."),
    ];

    public static BackendDescriptor Get(string id) =>
        All.FirstOrDefault(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new AuthentixException($"Unknown backend '{id}'. Choose from: {string.Join(", ", All.Select(b => b.Id))}.");

    private static BackendBuild Build(string asset, params string[] executables) =>
        new(Pattern(asset), [.. executables.Select(Pattern)]);

    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.CultureInvariant);
}
