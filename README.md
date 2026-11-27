# UPSight

**Open-source desktop monitor for budget USB UPS units that ship without usable software.**

> Status: **pre-development**. This repository currently contains design notes only. No code yet.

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

UPSight aims to be the friendly option: plug in the USB cable, open the app, see what your UPS is
doing, and let it shut your PC down cleanly when the battery runs low.

## Planned features (v1, Windows)

- Live dashboard: input/output voltage, load %, battery voltage, frequency, temperature, status flags
- History stored locally (SQLite) with charts and CSV export
- Runs in the background: closing the window minimizes it to the system tray
- Notifications on power loss and restore, battery low, and UPS fault
- Configurable clean shutdown: after N minutes on battery, or when the battery-low flag is set, with
  a cancellable countdown and a dry-run mode
- Diagnostics dump to help add support for other UPS models

Later: Linux support, a NUT client mode (talk to an existing NUT server), more protocol variants,
and a background service split. See [docs/ROADMAP.md](docs/ROADMAP.md).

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
| Makelsan Lion 1500 VA (line-interactive, firmware V3.8) | `0001:0000` `MEC0003` | Protocol confirmed with the probe script |

Reports from other models are welcome once the CLI exists.

## License

UPSight is licensed under the **GNU General Public License v3.0 or later**. See [LICENSE](LICENSE).
