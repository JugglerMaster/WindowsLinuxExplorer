# Windows Linux Explorer

A lightweight, easy-to-understand Windows 11 WinUI 3 app for browsing and transferring files over SSH/SFTP — dual-pane, with a clean, flat, low-ceremony UI.

> **Note:** This was inspired by WinSCP, but rebuilt to be lightweight and easy to understand. Where a heavy tool packs dozens of panels, window-docking layouts and overlays, this one stays minimal — a browse-left / browse-right layout with a small, plain-English surface. The goal is that opening it and immediately knowing what everything does, with no manual to guess.

## What it does

- Browse the **local** filesystem (left pane) and a remote SSH/SFTP target (right pane) side by side.
- Transfer files in either direction (local → remote and remote → local), queued in a transfer pane with live progress.
- Connect using **private keys** with **ssh-agent** forwarding (so already-loaded agent keys work without a passphrase prompt).
- Remember **host profiles** (name, user, host, key path, port) so you can reconnect in one click.
- Basic file operations: navigate, rename, delete, create folders — wired through the same providers the panes use.

It is **Windows 11 / Win32-only** and self-contained (no required .NET runtime install).

## Architecture

| Project | Role |
| --- | --- |
| `src/WindowsLinuxExplorer.Core` | Backend — `SshArgumentBuilder`, `OpenSshBackend` (ssh/sftp/scp), `TransferEngine`/`TransferQueue`, `ProfileStore`, `KnownHostsStore`, `ISshBackend`, `LocalFileProvider`/`RemoteFileProvider`, `RemotePath`. Pure `net8.0`, no UI. |
| `src/WindowsLinuxExplorer.App` | WinUI 3 app (`net8.0-windows10.0.22621.0`, Windows App SDK 1.8, `CommunityToolkit.Mvvm`). MVVM — `MainViewModel`, `FilePaneViewModel`, `TransferItemViewModel`; `FilePaneView`, `MainWindow`; `AppServices`/`FileOpener` helpers + dialogs. |
| `src/WindowsLinuxExplorer.Cli` | CLI entry point reusing the same core providers (browse/transfer without the UI). |
| `tests/WindowsLinuxExplorer.Core.Tests` | xUnit suite for the core backend (argument builder, known hosts store, profile store, remote path, SFTP list parser, Unix mode). |
| `src/WindowsLinuxExplorer.Msi` | WiX Toolset v7 all-users (per-machine, Program Files x64) installer. Builds the `.msi` from the publish tree into `artifacts/` — **not committed**. |

### Why Core is UI-free

`WindowsLinuxExplorer.Core` is plain `net8.0` with no UI imports, so the exact same SSH/SFTP/path/transfer logic is shared by the WinUI 3 app and the CLI. That keeps the backend testable headless (xUnit runs against it with no display) and keeps the app a thin view layer.

## Requirements

- Windows 11 (this is a WinUI 3 package; it does not install on Windows 10).
- .NET 8 SDK (`global.json` pins `8.0.425`, roll-forward latest feature).
- Windows App SDK build tooling for the app project (`Microsoft.WindowsAppSDK` 1.8 + `Microsoft.Windows.SDK.BuildTools.MSIX`).
- Win32 resources from the inbox Windows OpenSSH feature (`%WINDIR%\System32\OpenSSH`) — no third-party runtime.
- For the MSI: `WixToolset.Sdk` 7.0.1 (via the `.wixproj`).

## Build & run

```powershell
# Build the app and launch it (Debug)
.\Run-WindowsLinuxExplorer.ps1
```

Or directly:

```powershell
dotnet build src\WindowsLinuxExplorer.App
dotnet run --project src\WindowsLinuxExplorer.App
```

Release publish:

```powershell
dotnet publish src\WindowsLinuxExplorer.App -c Release
```

The self-contained `win-x64` publish output lands in
`src\WindowsLinuxExplorer.App\bin\Release\net8.0-windows10.0.22621.0\win-x64\publish\`.

## Tests

```powershell
dotnet test tests\WindowsLinuxExplorer.Core.Tests
```

Currently 78 tests, all passing.

## Installer

A WiX Toolset v7 **all-users (per-machine) MSI** is produced by `Create-Installer.ps1`:

```powershell
.\Create-Installer.ps1
```

It publishes the app, harvests the `publish/` tree (excluding `.pdb`, `createdump.exe`, `RestartAgent.exe`, `workloads.*.json`, satellite `.mui` resources (WiX ICE03 rejects exotic locale folder names for satellite files, so all non-neutral satellite resources are excluded), and a few stray runtime assets, then explicitly ships the 2 `en-us` `.mui` files so WindowsAppSDK can load the en-US strings, and emits `artifacts\WindowsLinuxExplorer.msi` (gitignored, never committed). The MSI:

- installs to `C:\Program Files\WindowsLinuxExplorer` (x64 Program Files),
- sets the app icon + Add/Remove Programs icon,
- installs an all-users desktop shortcut and an all-users Start Menu shortcut,
- writes the standard uninstall registry key (display name, publisher, install location, etc.),
- is self-contained (no external runtime needed).

## Repository layout

```
.
├── src
│   ├── WindowsLinuxExplorer.App/   # WinUI 3 frontend (MVVM)
│   ├── WindowsLinuxExplorer.Core/  # UI-free SSH/SFTP/transfer backend
│   ├── WindowsLinuxExplorer.Cli/   # CLI frontend (shared core)
│   └── WindowsLinuxExplorer.Msi/   # WiX all-users MSI (builds to artifacts/)
├── tests
│   └── WindowsLinuxExplorer.Core.Tests/
├── assets/
│   └── icon/generate_icon.py       # icon generator (not committed)
├── Create-Installer.ps1             # publish + MSI build (artifacts/)
├── Run-WindowsLinuxExplorer.ps1     # build + launch the app
└── artifacts/                       # gitignored; produced MSI lands here
```

## Screenshots

![Main window](Screenshots/Main.png)

![Add a host](Screenshots/Add Host.png)

![Connecting](Screenshots/Connect.png)

## Notes

- The app's icons are generated (`assets/icon/generate_icon.py`) and committed as `Assets/app.ico` — they are **not** part of the repo-supplied files.
- Nothing in `artifacts/` is committed. The MSI is produced locally by `Create-Installer.ps1`.
- No third-party runtime beyond the Windows App SDK; browse, transfer, and auth are all handled via the inbox `ssh`/`sftp`/`scp`.

## License

MIT - see [LICENSE](LICENSE).