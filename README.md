# Authentix

Authentix runs MS-DOS and Windows 98 games in the right emulator. It installs official emulator builds,
checks your ROM files, keeps a game library, and starts games from its desktop app, from a terminal or from LaunchBox.

It does not include emulators or ROMs.

| | Windows x64 | Windows ARM64 | Linux x64 | Linux ARM64 |
|---|---|---|---|---|
| 86Box | yes | yes | yes | yes |
| DOSBox Staging | yes | no | yes | no |
| DOSBox-X | yes | yes | no | no |
| Geardox | yes | yes | yes | yes |

DOSBox Pure and ScummVM are listed with links to their sites, but Authentix cannot install or start them yet.

## Run from source

You need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```bash
dotnet run --project src/Authentix.Desktop
dotnet run --project src/Authentix.Cli -- backends list
dotnet test
```

To build standalone apps, publish both to the same folder. The desktop app expects to find the CLI beside it
when it creates LaunchBox commands.

```bash
dotnet publish src/Authentix.Cli -c Release -r win-x64 --self-contained -o publish
dotnet publish src/Authentix.Desktop -c Release -r win-x64 --self-contained -o publish
```

Use `win-arm64`, `linux-x64` or `linux-arm64` for other computers.

## Command line

```text
authentix backends list
authentix backends install <backend>
authentix roms status [--files]
authentix roms import <path>...
authentix roms sync-86box
authentix roms xtide-update [--download]
authentix games add "Commander Keen" --exe C:\Games\KEEN\KEEN4E.EXE
authentix games list
authentix launch <game-id> [--wait] [--dry-run]
authentix launchbox export [<game-id>] [--format text|json]
```

Add `--help` to any command for its options. Set `GITHUB_TOKEN` if you reach GitHub's limit for anonymous requests.

Authentix keeps its data in your user profile. Use `--data-dir <folder>` or `AUTHENTIX_DATA_DIR` to change the folder.

## LaunchBox

In the desktop app, select **Copy LaunchBox command**, or run `authentix launchbox export <game-id>`. The command uses
`--wait`, so LaunchBox knows when the game ends.

## ROM files

- Authentix never downloads community ROM packs. It imports files that you supply and checks them by checksum.
- **Sync official 86Box ROMs** downloads the set that the 86Box project publishes, only when you ask for it.
  The ROMs belong to their copyright owners.
- XTIDE Universal BIOS updates are downloaded for setup only. You must configure them with `XTIDECFG.COM` before you
  import them.

## Good to know

- For Windows 98 games you supply an 86Box machine (`.cfg`) or a DOSBox-X `.conf`. Authentix does not create them yet.
- DOS programs need short file names: at most 8 letters or digits, without spaces.
- On Linux, import ROMs with the **Choose** buttons. Dragging files into the window works only on Windows.
- On Linux, Geardox needs the SDL3 system library.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the design and the checked facts behind it.
