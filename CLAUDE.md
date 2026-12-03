# UPSight: notes for Claude sessions

Open-source (GPL-3.0-or-later) desktop monitor for budget USB UPS units with the generic `0001:0000`
`MEC0003` chip. Stack: .NET 11 + Avalonia, Windows first. Progress is tracked in `docs/ROADMAP.md`
(M0 and M1 done except the Actions workflow; M2 done: Avalonia app with dashboard, tray, single
instance and Windows toasts, checked on the real UPS 2026-12-03; M3 done: SQLite history, History
tab with charts, CSV export; next is M4, shutdown and settings).

Read first: `README.md`, `docs/SAFETY.md`, `docs/PROTOCOL.md`, `docs/ARCHITECTURE.md`, `docs/ROADMAP.md`.

## Hard rules

- **The development PC is powered by the reference UPS.** On real hardware, only read USB string
  descriptor indices **3 (Q1), 12 (I), 13 (F)**. Never scan or try other indices, and never send
  test, beeper or shutdown commands. Ask the user before any new hardware experiment, and remind them
  to save their work.
- No raw-index or raw-command API in the transport layer. Use named queries only.
- Keep `UPSight.Core` free of UI and OS dependencies.

## Known facts (verified 2026-11-27)

- Reference UPS: Makelsan Lion 1500 VA / 900 W, firmware V3.8, Windows driver `HidUsb`, HID UsagePage
  `0x0086`, report lengths In 9 / Out 0 / Feature 16.
- `HidD_GetIndexedString` on a zero-access handle works. Sample `Q1` reply:
  `(222.0 000.0 222.0 015 50.0 27.5 29.0 00001000` followed by `\r` (every reply ends with one).
- `upsight probe` (src/UPSight.Cli) works on the reference UPS and replaces `tools/probe-hid.ps1`
  for normal use. The old script: run without `-TryOutputReport` (output reports are not supported
  on this unit).

## Conventions

- SDKs installed: .NET 10.0.404 and 11.0.100.
- Solution file format: `.slnx`.
- Source file header: `// SPDX-License-Identifier: GPL-3.0-or-later`
