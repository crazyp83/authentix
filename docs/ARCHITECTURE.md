# Authentix architecture and pitfall plan

Facts marked **verified** were checked on 2026-12-23 against the live GitHub API, the real release
archives, or upstream source at the release tag.

## 1. Solution layout

```
Authentix.sln
├── src/Authentix.Core      domain models, host detection, emulator manager, ROM manager, library, launcher
├── src/Authentix.Cli       `authentix` headless CLI (scripting and LaunchBox hand-off)
├── src/Authentix.Desktop   Avalonia MVVM GUI
└── tests/                  Authentix.Core.Tests, Authentix.Cli.Tests (xUnit)
```

Both front ends are thin shells over `AuthentixServices` in Core, so a game launched from LaunchBox, a
script or the GUI takes the same path. Core has no UI dependency, which keeps CLI start-up cheap.

### Data directory

Default: `<LocalApplicationData>/Authentix`. Override with `--data-dir` (CLI) or `AUTHENTIX_DATA_DIR`.

```
games.json                                  game library
tools/installed.json                        installed emulator manifest
tools/<backend>/<rid>/<version>/            one emulator install; architectures never mix
roms/user/<category>/...                    guided imports (searched first)
roms/user/unsorted/                         files that could not be identified
roms/86box/<version>/...                    official 86Box/roms snapshots, plus a hash manifest
roms/updates/xtide/r<revision>/             staged XTIDE downloads (never active automatically)
```

`<category>` is one of 86Box's own top-level folders: `machines`, `video`, `sound`, `scsi`, `network`,
`hdd`, `floppy`, `printer`, `rtc`.

### Why Avalonia (.NET) and not Tauri

| Concern | Avalonia / .NET | Tauri |
| --- | --- | --- |
| Rendering | Same Skia renderer on every target | WebView2 on Windows, WebKitGTK on Linux: two engines, distro-dependent versions |
| Runtime dependency | None when self-contained | WebView2 runtime, or WebKitGTK packages |
| Windows ARM64, Linux ARM64 | Cross-published from one x64 runner with `-r <rid>` | Needs a per-target native toolchain and WebKitGTK sysroot |
| LaunchBox CLI | Plain executable sharing the same Core assembly | Sidecar binary or a windowless mode of the GUI process |
| Language | C# throughout | Rust, TypeScript and an IPC boundary |

The cost is a larger self-contained download than a Tauri app that uses the system WebView.

## 2. Toolchain (verified)

| Component | Version | Note |
| --- | --- | --- |
| .NET SDK | 9.0.321 | **.NET 9 reached end of support on 2026-11-10.** See below. |
| Avalonia | 11.3.24 | Newest 11.x. 12.x exists but is outside the agreed stack. |
| CommunityToolkit.Mvvm | 8.4.2 | Partial-property syntax needs C# 14, so view models annotate fields. |
| System.CommandLine | 2.0.16 | Stable 2.x |
| SharpCompress | 1.0.0 | Only for the XZ layer; .NET has TAR but no XZ decoder. |
| xUnit | 2.9.3 | With runner 3.1.5 |

**.NET 9 is out of support.** It is the confirmed stack, so this skeleton targets it, but it no longer gets
security fixes. The target framework is set once in `Directory.Build.props` and the SDK once in
`global.json`; moving to .NET 10 LTS (supported until November 2028) means changing those two values and
regenerating the lock files. Do this before a public release.

## 3. Backends

Emulators are never forked or bundled. They are downloaded from the project's own GitHub releases, at the
user's request. PCem is out of scope.

| Backend | win-x64 | win-arm64 | linux-x64 | linux-arm64 | Platforms |
| --- | --- | --- | --- | --- | --- |
| 86Box | yes | yes (NDR) | yes | yes (NDR) | MS-DOS, Windows 98 |
| DOSBox Staging | yes | no asset | yes | no asset | MS-DOS |
| DOSBox-X | yes | yes | no asset | no asset | MS-DOS, Windows 98 |
| Geardox | yes | yes | yes | yes | MS-DOS |
| DOSBox Pure | descriptor only | | | | MS-DOS |
| ScummVM | descriptor only | | | | MS-DOS |

Geardox documents Windows up to 95, so it is never offered for a Windows 98 game.

DOS95 was evaluated and is not a Phase 1 backend. See [EVALUATED-BACKENDS.md](EVALUATED-BACKENDS.md).

### Asset names (verified)

| Repository | Tag | win-x64 | win-arm64 | linux-x64 | linux-arm64 |
| --- | --- | --- | --- | --- | --- |
| `86Box/86Box` | `v6.0` | `86Box-Windows-64-b9001.zip` | `86Box-NDR-Windows-ARM64-b9001.zip` | `86Box-Linux-x86_64-b9001.AppImage` | `86Box-NDR-Linux-arm64-b9001.AppImage` |
| `dosbox-staging/dosbox-staging` | `v0.83.1` | `dosbox-staging-windows-x64-v0.83.1.zip` | none | `dosbox-staging-linux-x86_64-v0.83.1.tar.xz` | none |
| `joncampbell123/dosbox-x` | `dosbox-x-v2026.12.01` | `dosbox-x-vsbuild-win64-2026.12.01-portable.zip` | `dosbox-x-vsbuild-arm64-2026.12.01-portable.zip` | none | none |
| `drhelius/Geardox` | `1.0.0` | `Geardox-1.0.0-desktop-windows-x64.zip` | `Geardox-1.0.0-desktop-windows-arm64.zip` | `Geardox-1.0.0-desktop-ubuntu24.04-x64.zip` | `Geardox-1.0.0-desktop-ubuntu24.04-arm64.zip` |

### Pitfalls and how they are handled

| Pitfall | Handling |
| --- | --- |
| `-setup.exe` sits beside the DOSBox Staging zip | Anchored regexes, one per RID |
| DOSBox-X also ships `mingw`, `lowend`, `win32`, `arm32` and `winXP` builds | Only `vsbuild-win64` and `vsbuild-arm64` match |
| DOSBox-X zips hold two `dosbox-x.exe` files (`Release` and `Release SDL2`) | The descriptor names the preferred path |
| Geardox ships builds for several Ubuntu versions | Newest build not newer than the host; the oldest build on other distributions |
| Geardox's Linux binary has no executable bit in the zip | The located executable is always made executable |
| Geardox on Linux needs `libSDL3`, which is not in the zip | Shown as a backend note |
| AppImages are downloaded without an executable bit | `chmod +x` after download |
| AppImages need FUSE | `APPIMAGE_EXTRACT_AND_RUN=1` is set when `/dev/fuse` is absent |
| An x64 build of Authentix under emulation on Windows ARM64 | Detection uses the OS architecture, not the process architecture |
| Corrupt or tampered downloads | GitHub's published SHA-256 `digest` is checked before extraction |
| DOSBox Pure's latest GitHub release is a `moved` tag with no assets | The project moved to Codeberg; descriptor only |
| ScummVM's GitHub releases have no assets | Descriptor only |

### GitHub API

- A `User-Agent` is always sent. Requests without one get a 403.
- `GITHUB_TOKEN` is optional and is sent only to `api.github.com`, never to asset hosts or redirects.
- A 403 or 429 with no remaining quota becomes a message with the reset time and the `GITHUB_TOKEN` hint.

### Archive safety

One extractor handles every archive. It resolves each entry against the destination and rejects the whole
archive on `..`, absolute paths, drive letters or alternate data streams. It also rejects links and enforces
entry-count and size limits. Installs extract into a staging folder and are moved into place only when
complete, so a failed download never damages a working install.

## 4. ROMs

### Official 86Box ROM set

**`86Box/roms` releases have zero binary assets** (verified for `v6.0`). An asset-based downloader finds
nothing. Authentix uses the release's `zipball_url` instead, which redirects to `codeload.github.com`, and
strips the single top-level folder (`86Box-roms-<sha>/`).

The set is matched to the installed 86Box tag. If that tag has no ROM release, the newest ROM release that is
not newer than 86Box is used, with a warning. This happens in practice: 86Box `v3.7.1` has only ROM set
`v3.7`. A manifest of SHA-256 and CRC32 values is written at sync time so later damage can be detected.

The upstream licence file says the ROMs are "property of their respective copyright owners" and are offered
"in the interest of preservation". The set is therefore downloaded only when the user asks for it, never in
the background. **Whether to offer this in a public release deserves a legal review.**

### Policy guard

`RomSourcePolicy` is an allow-list applied to every ROM download, including the final address after
redirects. It permits only the `86Box/roms` source archive and `xtideuniversalbios.org/binaries/`. There is no
setting to add sources, and `roms import` rejects URLs. Community ROM packs must be supplied by the user.

### Validation

Built-in profiles contain hashes only, computed from the official `v6.0` archive.

| Status | Meaning |
| --- | --- |
| `Valid` | Every file matches |
| `Missing` | At least one file is absent |
| `Mismatched` | A file has an unknown checksum |
| `Outdated` | A file matches a superseded version, or the ROM set or XTIDE revision is behind |

`Missing` and `Mismatched` block a launch, and the CLI can override this with `--force`. `Outdated` only warns.

### XTIDE Universal BIOS

- It is GPLv2, so a free download is allowed. Upstream publishes it on its own site, not on GitHub.
- A checksum comparison is wrong for XTIDE because `XTIDECFG.COM` rewrites the image with the user's
  settings. Images are recognised by the embedded signature and revision instead.
- 86Box `v6.0` bundles **r631**; upstream is at **r639** (verified).
- **Upstream binaries cannot be dropped in.** They are unpadded (`ide_at.bin` r639 is 6574 bytes but declares
  8192) and have no valid option-ROM checksum until saved by `XTIDECFG.COM`. The update hook therefore stages
  the files with `xtidecfg.com`, and the user imports the configured image.

## 5. Launching

| Backend | Arguments (verified against upstream) |
| --- | --- |
| 86Box | `--rompath <dir>` (repeatable), `--vmname`, `--fullscreen`, then `--config <file.cfg>` or `--vmpath <dir>` |
| DOSBox Staging | `--conf <file>`, `--fullscreen`, then the program path |
| DOSBox-X | `-conf <file>`, `-fastlaunch`, `-nopromptfolder`, `-fs`, `-exit`, then the program path |
| Geardox | `--fullscreen`, then the media or program path |

Arguments are passed as a list, never as a shell string, so spaces and quotes in paths are safe.

`Auto` considers backends that support the platform, have a build for this machine and can open the game's
file type. It prefers an installed one, in this order:

- MS-DOS: DOSBox Staging, DOSBox-X, Geardox, 86Box
- Windows 98: 86Box, DOSBox-X

DOSBox Staging 0.83.1 quits with exit code 0 and no window when the program's own file name breaks DOS 8.3 rules
(spaces, more than 8 characters, accents). Authentix rejects such names with a clear message instead. Folder names
and disk images are not affected.

86Box needs a machine configuration, so it is never chosen for a bare `.exe`.

### LaunchBox

LaunchBox tracks a game for as long as the started process lives. Exported commands use
`launch <game-id> --wait`, so the CLI stays alive until the emulator closes and returns its exit code.
Without `--wait` the CLI returns as soon as the emulator has started; on Linux the emulator gets its own
session, so it outlives the terminal. The CLI is a console program, so Windows
may show a console window behind the emulator.

## 6. CI

`build` compiles once and uploads the output. `test` downloads it and runs the compiled test assemblies on
Windows and Linux, x64 and ARM64, so a failed test leg can be re-run without a rebuild. `publish-smoke`
produces a self-contained build for each RID. NuGet packages are cached by OS and lock-file hash, and restore
runs in locked mode.

## 7. Known gaps after Phase 1

- **No drag-and-drop on Linux.** Avalonia 11.3 cannot receive file drops on X11 (verified: the assembly has no
  XDND support); Avalonia 12 can. Linux users get the file and folder pickers.
- No creation of 86Box machines or Windows 98 disk images; the user supplies them.
- No x64 fallback for DOSBox Staging on Windows ARM64.
- No installers, code signing or self-update.
