# Roadmap

## M0: Repository setup

- [x] `git init`, `.gitignore` (dotnet), `.editorconfig`
- [x] `UPSight.slnx`, `Directory.Build.props` (net11.0, nullable, TreatWarningsAsErrors)
- [x] Project skeletons from [ARCHITECTURE.md](ARCHITECTURE.md)
- [ ] GitHub repo plus Actions workflow (build and test on `windows-latest`) (repo created 2026-12-01 at `mcanyucel/upsight`; Actions workflow deferred)
- [x] Decide the GPL header style for source files (SPDX line: `// SPDX-License-Identifier: GPL-3.0-or-later`)

## M1: Protocol and CLI (no UI)

- [x] `UPSight.Core.Protocol`: parsers for `Q1`, `I`, `F` with unit tests from the captured replies in
      [PROTOCOL.md](PROTOCOL.md), plus malformed and blank cases
- [x] `UPSight.Transport.WindowsHid`: discovery of `VID_0001&PID_0000` and `QueryAsync` via
      `HidD_GetIndexedString` (port the logic from `tools/probe-hid.ps1`)
- [x] `MockTransport` (`UPSight.Transport.Mock`): scripted replies per query, failure steps, the
      reference unit's captured replies. `RecordingTransport` records any transport for `dump`, and
      `MockTransport.FromRecording` plays a dump file back (`watch --replay dump.json`)
- [x] `UPSight.Cli`: `list` (devices), `probe` (one Status/Info/Rating), `watch` (live table),
      `dump` (diagnostics bundle for bug reports). `list` and `probe` are done and verified on the
      reference UPS. `watch` is done (one line per reading, colour by state, notes on flag changes,
      `--interval`, `--no-color`, `--mock` plays a simulated power cut). `dump` is done (JSON on
      standard output: info, rating and N status replies, raw, with timing; `--count`, `--interval`,
      `--mock`). `watch --replay dump.json` plays a dump at its recorded pace and stops at its end.
      `dump` and `watch --replay` are verified on the reference UPS. The CLI uses `System.CommandLine`
- [x] Verify on the reference UPS: captured 2026-11-30 with `upsight dump -n 120 -i 1` while the
      mains plug was pulled for about 48 s (`tests/recordings/reference-unplug-2026-11-30.json`).
      Bit b7 flips and the battery fell from 27.1 V to about 25.0 V. The on-battery replies are in
      PROTOCOL.md, `MockScenarios.PowerCut` uses the real ones, and a replay test checks the capture

## M2: App basics

- [x] Avalonia app shell, dashboard with live values and status: `UpsStateTracker` and `UpsMonitor`
      in Core, `IUpsSource`, CommunityToolkit.Mvvm with a DI composition root, `--mock`, a Dashboard
      tab (state badge, value tiles, battery Full / OK / Low from `BatteryGauge`) and a Details tab.
      Checked on the reference UPS 2026-12-03 (probe, then the app for a minute on mains)
- [x] Tray icon with state, hide-to-tray on close, single instance
- [x] Toast notifications for state changes (Windows toasts; "Pause notifications" in the tray menu,
      saved in the settings since M4)

## M3: History and charts

- [x] SQLite storage with retention (`SqliteHistoryStore`, `HistoryRecorder`), recorded by the app
- [x] Charts (ScottPlot 5, chosen 2026-12-03), time-range selector: a History tab
- [x] CSV export (History tab, `HistoryCsv`)

## M4: Shutdown and settings

- [x] Shutdown rule with countdown, cancel and dry-run: `ShutdownRule` (Core), `ShutdownViewModel`
      and the countdown window, `WindowsShutdownService`. Tried with `--mock-outage` in a dry run;
      a real shutdown waits for the end-to-end test
- [x] Settings tab with Save and Revert (`SettingsViewModel`), load in W from the rating, start with
      Windows (`RunKeyStartup`, `--hidden`). Tried with `--mock`; start with Windows not yet ticked
      on a real start
- [x] Polling schedule (decided 2026-12-03): the set interval on mains (default 10 s, 2 to 60 s),
      every 2 s off mains or after a failed reading, so a slow rate never delays following a power
      cut. No night hours. `PollSchedule` (Core) chooses the next interval. Maybe later:
      `watch --adaptive`
- [ ] End-to-end test on the reference UPS (save work first)

## M5: Release

- [ ] Self-contained single-file build (done by `tools/build-installer.ps1`; Native AOT not tried yet)
- [x] Uninstall cleanup (in the installer; the history and settings go only if the user says so): the toast app ID key `HKCU\Software\Classes\AppUserModelId\UPSight`,
      `%LOCALAPPDATA%\UPSight\`, the settings in `%APPDATA%\UPSight\`, and the `Run` key once "start
      with Windows" exists
- [x] Installer: Inno Setup, `installer/UPSight.iss`, built with `tools/build-installer.ps1`
- [x] Optional automatic updates and an About window, through app-update-server
- [ ] README screenshots, GitHub release, then winget

## Later

- Linux backend (hidapi with libusb, udev rule, packaging)
- NUT client mode (TCP 3493) for every UPS that NUT supports
- More variants: `cypress`, `fabula`, `hunnox`, Voltronic `0665:5161`
- Service / app split
- Localization (English and Turkish first)

## Open questions

- How does the chip behave when Windows sleeps and resumes, and on USB unplug/replug?
- What does `Q1` report near battery low (b6) and with AVR active (b5) on the reference unit? Capture
  real samples for tests; `MockScenarios.PowerCut` still makes these up.
- Exact NUT `krauler` index table: verify against NUT source (`drivers/nutdrv_qx.c` /
  `drivers/blazer_usb.c`) before documenting any non-query index as known.

### Answered

- Is the reply to index 3 cached by the chip? Yes: the values change only every 3 to 4 s, however
  often they are read (2026-11-30, see [PROTOCOL.md](PROTOCOL.md#on-battery-reference-unit)).
- Does reading `Q1` too often upset the chip? One read per second for 120 s: no errors, replies in
  1 to 2 ms. Faster than every 2 s gains nothing because of the cache (2026-11-30).
- What does `Q1` report on battery? Captured 2026-11-30: b7 set, input and frequency zero, output a
  fixed 220.0 (see [PROTOCOL.md](PROTOCOL.md#on-battery-reference-unit) and
  `tests/recordings/reference-unplug-2026-11-30.json`).
