# UPSight

**Open-source desktop monitor for budget USB UPS units that ship without usable software.**

> Status: **early pre-release**. The app works on the reference UPS, but the automatic shutdown has
> only been tried in dry runs so far. Do not rely on it to protect your work yet.

## Install

Download the setup file from [Releases](https://github.com/mcanyucel/upsight/releases) and run it.

- Needs 64-bit Windows 10 version 2004 (build 19041) or later. .NET is included.
- Installs for the current user, without administrator rights or a driver.
- The installer is not code-signed, so Windows SmartScreen may show a warning.
- Quit UPSight from its tray icon before upgrading or uninstalling. Uninstall asks whether to delete
  your history and settings.

## Why

Millions of cheap line-interactive UPS units (sold under many brand names) contain the same generic
USB interface chip, which identifies itself as `VID 0x0001 / PID 0x0000`, product string `MEC0003`.
They speak a Megatec "Q1"-style protocol, but:

- Windows does **not** recognize them as a UPS (they are not standard HID Power Devices), so there
  is no battery icon and no automatic shutdown.
- Vendor software is old, paid, brand-locked, or no longer downloadable.
- [Network UPS Tools (NUT)](https://networkupstools.org/) supports them on Linux (`nutdrv_qx` /
  `blazer_usb`, `krauler`-style subdriver), but it is a server toolkit configured through text files,
  not a desktop app, and its Windows support is experimental.

UPSight is meant to be the friendly option: plug in the USB cable, open the app, see what your UPS is
doing, and let it shut your PC down cleanly when the battery runs low.

## Features (Windows)

- Live dashboard: input/output voltage, load %, battery voltage, frequency, temperature, status flags
- History stored locally (SQLite) with charts and CSV export
- Runs in the background: closing the window minimizes it to the system tray
- Notifications on power loss and restore, battery low, and UPS fault
- Configurable clean shutdown (off by default): after N minutes on battery, or when the battery is
  low, with a cancellable countdown and a dry-run mode
- Updates (optional): the first start asks whether to check for them automatically. UPSight then looks
  for a new version when it starts, and asks before installing it. A check sends only the UPSight
  version and the processor type to the update server
  ([app-update-server](https://github.com/mcanyucel/app-update-server)). To change it or check by hand,
  open **About** from the tray icon or the Settings tab
- Diagnostics dump to help add support for other UPS models

Planned: Linux support, a NUT client mode (talk to an existing NUT server), more protocol variants,
and a background service split. See [docs/ROADMAP.md](docs/ROADMAP.md).

## Command-line tool

An optional component of the installer; it goes into the app's folder and is not added to `PATH`.

| Command | What it does |
|---|---|
| `upsight list` | List connected UPS units |
| `upsight probe` | Read status, info and rating once |
| `upsight watch` | Show a line per reading until Ctrl+C |
| `upsight dump > dump.json` | Save raw replies for a bug report |

`upsight watch --mock` and `UPSight.App.exe --mock` play a simulated power cut, with no UPS needed.

## Build from source

Needs the .NET 11 SDK.

```
dotnet run --project src/UPSight.App -- --mock
dotnet test --solution UPSight.slnx
```

To build the installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and run
`pwsh -File tools/build-installer.ps1`. The result is in `artifacts/installer/`.

## Tech stack

- .NET 11, C#
- [Avalonia UI](https://avaloniaui.net/) (cross-platform, Windows first)
- Windows HID API via P/Invoke (no driver installation needed)
- SQLite via `Microsoft.Data.Sqlite`

## Documentation

| Document | Contents |
|---|---|
| [docs/PROTOCOL.md](docs/PROTOCOL.md) | What we know about the USB protocol, with real captured responses |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Solution layout, components, technical decisions |
| [docs/ROADMAP.md](docs/ROADMAP.md) | Milestones and open questions |
| [docs/SAFETY.md](docs/SAFETY.md) | Rules for talking to real hardware (read this before touching a UPS) |
| [tools/probe-hid.ps1](tools/probe-hid.ps1) | The PowerShell probe that first read data from the reference UPS |

## Tested hardware

| UPS | USB ID | Status |
|---|---|---|
| Makelsan Lion 1500 VA (line-interactive, firmware V3.8) | `0001:0000` `MEC0003` | App and command-line tool work |

Reports from other models are welcome: open an
[issue](https://github.com/mcanyucel/upsight/issues) and attach the output of `upsight dump`.

## License

UPSight is licensed under the **GNU General Public License v3.0 or later**. See [LICENSE](LICENSE).
The installer includes third-party components under their own licences, listed in the
`THIRD-PARTY-NOTICES.txt` it installs.
