# Roadmap

## M0: Repository setup

- [x] `git init`, `.gitignore` (dotnet), `.editorconfig`
- [x] `UPSight.slnx`, `Directory.Build.props` (net11.0, nullable, TreatWarningsAsErrors)
- [x] Project skeletons from [ARCHITECTURE.md](ARCHITECTURE.md)
- [ ] GitHub repo plus Actions workflow (build and test on `windows-latest`) (deferred: repo is local only for now)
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
      `--interval`, `--no-color`, `--mock` plays a simulated power cut); it has only run with
      `--mock` so far. `dump` is done (JSON on standard output: info, rating and N status replies,
      raw, with timing; `--count`, `--interval`, `--mock`); it has only run with `--mock` so far.
      `watch --replay dump.json` plays a dump at its recorded pace and stops at its end.
      The CLI uses `System.CommandLine`
- [ ] Verify on the reference UPS: run `upsight watch > unplug.log` (or a long `dump`), pull the
      mains plug briefly and confirm that bit b7 flips and the battery voltage drops. Add the
      captured on-battery replies to PROTOCOL.md and replace the made-up ones in `PowerCutScenario`

## M2: App basics

- [ ] Avalonia app shell, dashboard with live values and status
- [ ] Tray icon with state, hide-to-tray on close, single instance
- [ ] Toast notifications for state changes

## M3: History and charts

- [ ] SQLite storage with retention
- [ ] Charts (pick LiveCharts2 vs ScottPlot here), time-range selector
- [ ] CSV export

## M4: Shutdown and settings

- [ ] Shutdown rule with countdown, cancel and dry-run
- [ ] Settings UI, start with Windows
- [ ] Polling schedule: the interval on mains, optional night hours, always fast on battery, low
      battery, fault or after an error (a slow night rate must not delay noticing a power cut). The
      choice of the next interval lives in `UPSight.Core` so it is unit-tested; maybe `watch --adaptive`
- [ ] End-to-end test on the reference UPS (save work first)

## M5: Release

- [ ] Self-contained single-file build (try Native AOT)
- [ ] README screenshots, GitHub release, then an installer, then winget

## Later

- Linux backend (hidapi with libusb, udev rule, packaging)
- NUT client mode (TCP 3493) for every UPS that NUT supports
- More variants: `cypress`, `fabula`, `hunnox`, Voltronic `0665:5161`
- Service / app split
- Localization (English and Turkish first)

## Open questions

- Is the reply to index 3 cached by the chip or fresh on every read? Check by reading quickly in a loop
  while unplugging mains.
- How does the chip behave when Windows sleeps and resumes, and on USB unplug/replug?
- Does reading `Q1` too often (under 1 s) upset the chip?
- What does `Q1` report during on-battery operation and near battery low on the reference unit?
  Capture real samples for tests.
- Exact NUT `krauler` index table: verify against NUT source (`drivers/nutdrv_qx.c` /
  `drivers/blazer_usb.c`) before documenting any non-query index as known.
