# Architecture

## Decisions so far

| Topic | Decision | Reason |
|---|---|---|
| Language / runtime | C# on **.NET 11** | Maintainer's main stack. .NET 11 is supported until about Nov 2028 |
| UI | **Avalonia** | Cross-platform (Windows now, Linux later), tray support built in |
| First platform | **Windows only** for v1 | Linux needs a different USB backend (libusb plus udev rules). Keep the door open but don't block on it |
| USB on Windows | Windows HID API via P/Invoke (`hid.dll`, `kernel32.dll`) | Works with the in-box `HidUsb` driver, no driver install, no extra library |
| USB on Linux (later) | `hidapi` (libusb backend) or libusb directly | The hidraw backend cannot read indexed string descriptors |
| Storage | SQLite (`Microsoft.Data.Sqlite`) | Local, zero setup |
| Charts | ScottPlot 5 (`ScottPlot.Avalonia`), chosen 2026-12-03 | MIT, GPL-compatible; handles long, dense time series (a 2 s poll gives about 43k samples a day) |
| License | **GPL-3.0-or-later** | All planned dependencies (Avalonia, ScottPlot, Microsoft.Data.Sqlite) are MIT, which is compatible |

## Solution layout (planned)

```
upsight/
  UPSight.slnx
  Directory.Build.props        net11.0, nullable, warnings as errors, GPL header policy
  src/
    UPSight.Core/              no UI, no OS calls
      Protocol/                Megatec Q1/I/F parsers, status flags, sample model
      Monitoring/              poll loop, state tracker (OnMains / OnBattery / LowBattery / Fault / CommLost)
      Rules/                   notification and shutdown rules (pure, testable)
      History/                 history records, IHistoryStore, HistoryRecorder (batched writes)
      Settings/                AppSettings with limits, SettingsJson (settings.json)
      Abstractions/            IUpsTransport, IUpsSource, INotifier, IShutdownService
    UPSight.Transport.WindowsHid/
                               device discovery (SetupAPI or PnP), HidD_GetIndexedString queries
    UPSight.Transport.Mock/    scripted replies, and recordings (dump files) of a real UPS
    UPSight.Storage.Sqlite/    sample history, retention, CSV export
    UPSight.Power.Windows/     WindowsShutdownService: shut down or hibernate the computer
    UPSight.App/               Avalonia: dashboard, charts, tray, settings, notifications,
                               start with Windows (Startup/, the Run key)
    UPSight.Cli/               upsight list | probe | watch | dump (diagnostics, bug reports)
  tests/
    UPSight.Core.Tests/        parser tests built from captured replies, rule/state machine tests
    UPSight.Cli.Tests/         watch line formatting, the watch and dump loops, option parsing
    UPSight.Storage.Sqlite.Tests/
                               the SQLite history on a temporary file
  docs/
  tools/
```

## Key components

### Transport

```csharp
public interface IUpsTransport : IAsyncDisposable
{
    UpsDeviceInfo Device { get; }
    Task<string> QueryAsync(UpsQuery query, CancellationToken ct);  // UpsQuery = Status | Info | Rating
}
```

- `UpsQuery` is a closed enum. There is no raw-index API (see [SAFETY.md](SAFETY.md)).
- `IUpsSource.OpenFirst()` finds and opens a UPS and says why when it cannot (no exception):
  `WindowsHidUpsSource` for the real one, `MockUpsSource` for the simulated power cut in
  `MockScenarios.PowerCut()`. The CLI and the app pick one for `--mock`; the caller owns the transport.
- The Windows HID implementation opens the device with zero access rights and calls
  `HidD_GetIndexedString`. It must serialize calls (one at a time) and apply a timeout.
- A `MockTransport` (`UPSight.Transport.Mock`) that answers from scripted replies is used by tests and
  for UI work without hardware.
- `RecordingTransport` wraps any transport and writes down each query with its raw reply or error
  and its timing. `upsight dump` saves that as JSON (`RecordingJson`, format `upsight-dump/1`): plain
  ASCII, raw replies only, `at`/`ms` in milliseconds. `RecordingJson.Read` and
  `MockTransport.FromRecording` play a dump back, so a dump from someone's UPS becomes a test case
  or a `watch --replay` session without the hardware.

### Monitoring

- Poll loop (`UpsMonitor`): a fixed interval (2 s by default, for the CLI and tests), or one chosen
  after each reading; the app uses `PollSchedule.After` (see Polling schedule below), timed from the
  start of the reading so it does not drift. `ReadAllAsync` returns an `IAsyncEnumerable<UpsSample>`,
  one record per reading, failed ones included: UTC timestamp, parsed status, raw reply, error, state
  and state change. Consumed with `await foreach` on the UI thread, so no dispatcher is needed. It only
  sends the Status query. Device rediscovery after unplug/replug comes later (needs a transport factory).
- State tracker (`UpsStateTracker`): `Unknown`, `OnMains`, `OnBattery`, `LowBattery`, `Fault` (b4 UPS
  failed or b1 shutdown active), and `CommLost` after 3 failed readings in a row. It decides from the
  status flags only, never from the voltages. Each reading returns the change it caused, if any; the
  poll loop raises events for them. (`OnMains`, not `Online`: "online" is a UPS type, flag b3.)
- Hot-plug: rediscover the device if it disappears, and back off when no device is found.

### Rules

- Notification rules (`NotificationRules.For(change)`): power cut, battery low, power restored, UPS
  fault and fault cleared, UPS not answering and answering again. Quiet when the app starts on mains
  and when a low battery flag flickers off.
- Notifications go through `INotifier` (Core). `WindowsToastNotifier` (project
  `UPSight.Notifications.Windows`, `net11.0-windows10.0.19041.0`) shows WinRT toasts with no extra
  package. As an app without an installer it registers its app ID under
  `HKCU\Software\Classes\AppUserModelId\UPSight` (name and icon; the icon is a PNG written to
  `%LOCALAPPDATA%\UPSight\toast-icon.png` on each start). All toasts share one tag, so the newest
  replaces the last. Failures are swallowed. With `--mock` the titles start with "Simulated:".
  Because of this project the app targets `net11.0-windows10.0.19041.0`; for Linux it will
  multi-target and reference the toast project only for Windows. Core, transports and CLI stay
  `net11.0`.
- Shutdown rule (decided 2026-12-03, M4): the countdown starts after **5 min** on battery, or when
  **5 readings in a row** say the battery is low (the UPS's b6 flag, or `BatteryGauge` Low below
  23.0 V); both can be set. The countdown (**60 s**) is a window on top of the others, plus a toast,
  and stops by itself when mains returns. Cancel: the on-battery timer does not start again in the
  same outage, but low battery can still start **one** more countdown. Then
  `IShutdownService` shuts down (default) or hibernates; apps are force-closed, since one "Save
  changes?" dialog with nobody at the desk would block the shutdown until the battery dies. Mode
  `Off` (default) / `DryRun` (countdown and notification, no shutdown) / `On`. Never on `CommLost`
  (docs/SAFETY.md), and never a real shutdown with `--mock`, whatever the settings say.
  `ShutdownRule` (Core, `Rules/`) is the logic, with no clock and no OS: `Observe(sample, settings)`
  per reading, `Tick(now, settings)` about once a second, `Cancel()`; each returns
  `CountdownStarted`, `CountdownStopped` (power back, cancelled, UPS lost, turned off) or
  `ShutdownDue` (with the mode, so a dry run only says so), and the app carries it out. Details: an
  outage runs from the first reading with b7 (not in a self-test) to the first good reading without
  it, so mains back for one reading restarts the timer (low battery still covers flapping mains); a
  failed reading changes nothing, and the end of a countdown waits for a good reading; `CommLost`
  stops the countdown and the low-battery run but keeps the outage's start; low battery counts only
  on battery (a low battery on mains is charging). After a shutdown is due (dry run too), nothing
  more starts in that outage.
- Carrying it out: `ShutdownViewModel` (App) feeds the rule every reading and keeps the countdown's
  text; `CountdownController` shows `CountdownWindow` while it runs (topmost, not activated so an
  Enter typed elsewhere cannot press Cancel; closing it by hand is refused, but Windows ending the
  session always wins) and ticks it once a second. The countdown toasts show even while
  notifications are paused. `WindowsShutdownService` (`UPSight.Power.Windows`) switches on the
  shutdown privilege, then calls `InitiateShutdownW` (power off, apps of every session closed
  without asking, reason "power, environment" in the event log) or `SetSuspendState` to hibernate;
  a failed hibernate shuts down instead. Two guards keep a simulated UPS from turning anything off:
  with `--mock` the container registers a service that does nothing, and `ShutdownViewModel` turns
  `On` into a dry run whenever the UPS or the service is simulated. No test calls the Windows
  service. The readings of the last few seconds that the recorder has not written yet are lost
  in a real shutdown (state changes are already on disk).
- Rules are pure functions over (state, samples, settings, clock) so they can be unit tested.
- Polling schedule (decided 2026-12-03, M4): the set interval on mains (default **10 s**, 2 to
  60 s); every 2 s whenever the UPS is not on mains or a reading failed, so a power cut is seen
  within one mains interval and followed closely after. No night hours. The charts' gap rule scales
  with the mains interval (2.5 intervals, at least 10 s). A new interval applies from the next reading.

### History

Decided 2026-12-03.

- `IHistoryStore` (Core, `History/`) with `SqliteHistoryStore` (`UPSight.Storage.Sqlite`). The
  database lives in `%LOCALAPPDATA%\UPSight\`. Three tables, times in Unix milliseconds (UTC):
  - `samples`: every reading at the poll rate, failed ones included (state only, values null).
    Repeated readings are kept: the chip refreshes only every 3 to 4 s, but a gap between rows must
    keep meaning "the app was not running". Kept **7 days** (about 2.5 MB a day).
  - `samples_1min`: min / average / max of each value per minute, recomputed from `samples` for the
    minutes each write touches (so a minute split over two writes comes out whole). Kept **30 days**.
  - `events`: state changes, kept **forever** (they are few).
- Retention is `HistoryRetention` (default 7 d / 30 d); the M4 settings can raise it.
- `HistoryRecorder` (Core) batches the writes: when the oldest queued reading is 10 s old, at once on a
  state change (a power cut is on disk before anything else), and on dispose (quit). It prunes on the
  first write and then hourly. It goes by the readings' times, not a clock. A failed write drops the
  batch, so a broken disk cannot fill the memory.
- SQLite in WAL mode with `synchronous = NORMAL`. `PRAGMA user_version` holds the schema version; a
  file from a newer version is refused. `UpsState` values are stored, so they must never be renumbered.
- One connection, one operation at a time, run on the thread pool so the UI thread never waits for
  the disk.
- In the app: `MainWindowViewModel.RunAsync` feeds every reading to a `HistoryRecorder`. The writes
  do not take the loop's cancellation token (a write cut short would drop the queued readings). A
  failed write never stops the monitoring: the Details tab shows "History not saved: ..." until a
  batch is written again. If the file cannot be opened, the container holds a store that fails every
  call with the reason. `--mock` writes `history-mock.db`, so a simulated power cut never reaches the
  real `history.db`. Quit (tray menu) stops the loop and waits up to 5 s for its last write; when
  Windows ends the app instead, the last few seconds of readings may be lost (state changes are
  already on disk).

### App (Avalonia)

- MVVM with CommunityToolkit.Mvvm (`[ObservableProperty]` partial properties), compiled bindings
  (`x:DataType`, `AvaloniaUseCompiledBindingsByDefault`) for trimming and Native AOT.
- Composition root: `App.OnFrameworkInitializationCompleted`. `AppServices.Build(mock)` registers the
  services with Microsoft.Extensions.DependencyInjection (`ValidateOnBuild`). Only `App` resolves from
  the container; everything else takes its dependencies through its constructor (no `Ioc.Default`).
  The window is created with `new` (Avalonia's XAML loader wants a parameterless constructor).
- The transport is not in the container: `MainWindowViewModel.RunAsync` opens it through `IUpsSource`,
  runs a `UpsMonitor` on it with `await foreach` on the UI thread, and disposes it.
- `--mock` (also in release builds) uses `MockUpsSource`; the title then says "simulated UPS". Rider
  has a "UPSight.App (mock)" launch profile. `--mock-outage` plays `MockScenarios.LongOutage`
  instead (20 s on mains, then on battery for good, low after 3 min), to try the shutdown rule with
  the settings in `settings-mock.json`.

- Four tabs on one view model. Dashboard: a state badge coloured by state (green on mains, amber on
  battery, red for low battery, fault or not answering) and value tiles; the load also in W once the
  rating is entered ("about 108 W": the UPS reports only a percentage). History: the charts (its
  own `HistoryViewModel`, made by `MainWindowViewModel`). Details: device, firmware, nominal
  battery, the rating, the raw last reply and flags. Settings: its own `SettingsViewModel`.
- Battery: no percentage (Q1 has only a voltage). `BatteryGauge` (Core) gives Full / OK / Low per
  lead-acid cell: the UPS's own b6 flag first, then thresholds (full 26.8 V on mains or 25.6 V on
  battery, low below 23.0 V, for a 24 V pack). On mains "OK" is shown as "OK, charging".
- Charts (decided 2026-12-03): four stacked ScottPlot charts in one `AvaPlot` (`Multiplot`, shared
  time axis): voltage in/out, battery voltage, load %, temperature (kept although the reference unit
  holds 29.0 °C: other units may not). Ranges 10 min, 1 h, 24 h, 7 d (`HistoryRange`, Core); past
  a day they read the per-minute summaries and draw the average with a light min-max band. Amber
  bands where the UPS ran on battery (`HistoryRanges.OnBatteryPeriods`; an app restart ends a
  period left open). A gap in the readings (over 10 s, or a missing minute) becomes NaN in
  `HistoryChartData`, so the line breaks instead of bridging it. Live readings redraw 10 min and 1 h
  at once, 24 h and 7 d about once a minute and on a state change; the last minute of live readings
  is kept aside to fill in what the recorder has not written yet. The charts follow the newest
  readings until the user zooms or pans; "Reset zoom" follows again.
- `HistoryView` code-behind is the only ScottPlot code: it draws each `HistoryChartData` snapshot,
  changing a plot only inside `lock (plot.Sync)` (Avalonia may draw it on the render thread), and
  styles the charts for the light or dark theme. `Multiplot.CollapseVertically` does not support
  date axes in 5.1.59, so the upper charts hide their time labels by hand.
- CSV export (decided 2026-12-03): "Export CSV..." in the History tab writes every reading of the
  selected range (raw readings are kept 7 days, which covers every range), the ones not yet written
  included. `HistoryCsv` (Core): RFC 4180 with CRLF and a header; columns `time, state, input_v,
  input_fault_v, output_v, load_pct, frequency_hz, battery_v, temperature_c, flags`; times as ISO
  8601 local time with offset (`2026-12-03T14:16:49+03:00`); invariant numbers with a decimal point
  whatever the language, so a file reads the same on every machine (a Turkish Excel may need its
  import wizard); empty values for a failed reading; flags as 8 bits, b7 first. The view shows the
  save dialog; `HistoryViewModel.ExportAsync` writes on the thread pool and reports in the tab.
- Tray (`TrayController`): the icon (drawn at run time by `StateIcons` in the badge colour, also used
  as the window icon) and its tooltip follow the state; a click opens the window. Closing the window
  hides it to the tray (only when the user closes it: Windows shutdown or logoff still closes the
  app). Menu: Open, Pause notifications, Quit.
- Settings (decided 2026-12-03, M4): a Settings tab with Save and Revert, so a half-typed number never
  takes effect. Poll interval, UPS rating (VA/W, for the load in W), the shutdown rule,
  notifications on/off (the tray's "Pause notifications" is the same setting, so it is remembered),
  data retention, start with Windows (HKCU `Run` key, off until ticked; started that way, the app
  goes to the tray without showing the window). `AppSettings` (Core, `Settings/`) holds them with
  their limits (`SettingLimits`); `SettingsJson` reads and writes `settings.json` field by field,
  each name with its unit (`pollIntervalSeconds`). Reading never fails: a missing value takes its
  default silently (an older file), a wrong one takes its default and is reported, so a broken
  shutdown mode comes out `Off`. `SettingsStore` (App) writes through a temporary file moved over the
  old one. `--mock` uses `settings-mock.json`. Start with Windows lives in the registry only, not in
  the file.
- Settings tab (`SettingsViewModel`): the fields are text, checked as they are typed with the same
  messages as `AppSettings.Validate` (each `SettingRange` carries its name); Save is enabled only
  with changes and no problems. A save takes effect at once through `SettingsStore.Changed`: the
  poll interval after the current wait, the retention at the next hourly prune, the shutdown rule at
  the next reading. When the settings change elsewhere (the tray's pause), fields not edited follow
  them and edited ones stay. Start with Windows (`IStartupRegistration`, `RunKeyStartup`): the value
  `UPSight` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, holding the quoted exe path
  and `--hidden`; ticked only when it points at this copy. With `--hidden` the app does not show its
  window (it is not made the lifetime's main window), and a second copy started that way does not
  bring up the first. Not available with `--mock`, so a test run never registers itself.
- Single instance (`SingleInstance`): a named mutex per user session (`Local\UPSight`, or
  `Local\UPSight.Mock` with `--mock`); a second copy signals a named event so the first shows its
  window, then exits. Settings stored as JSON in `%APPDATA%\UPSight\`, database in
  `%LOCALAPPDATA%\UPSight\`.

### Updates (decided 2026-12-30)

The same approach as Oriel: `Bridgewiz.AppUpdate.Avalonia` (check, download, SHA-256 check, dialog)
against the author's app-update-server, which knows the app as "UPSight" (`AppInfo`).

- `AboutWindow` has the "Check for updates automatically" box and Check now. It opens by itself while
  `checkForUpdates` in the settings is null (not asked yet); nothing goes online before it is closed.
- `UpdateController` checks once per start. When the app starts in the tray, a toast announces the
  update and the offer waits until the window is opened. A failed check is tried again then.
- An update never installs while the UPS is on battery or a countdown runs (`UpdateGuard`): installing
  closes the app, and with it the shutdown rule, for a few seconds.
- Before the silent installer starts, the app lets go of its mutex (`SingleInstance.Release`); the
  installer would give up otherwise. Then it quits as usual, and the installer opens it again.
- Debug builds never check by themselves. To test a release: `--mock --update-server http://...`.
- To publish an update: `tools/build-installer.ps1`, then `tools/upload-update.ps1 -Notes "..."` with
  the server's key in `AUS_API_KEY`. The key never goes into the app or the repository.

### Later: service split

For shutdown to work when no one is logged in, the monitoring core could later run as a Windows
Service (or a systemd unit on Linux), with the Avalonia app as a client over a named pipe or local
socket. Keep `Core` free of UI dependencies so this split is cheap.

## Packaging (to decide)

- Self-contained single-file publish for `win-x64`. Try Native AOT (Avalonia supports it, but check
  trimming warnings).
- Installer (decided 2026-12-30): Inno Setup 6, `installer/UPSight.iss`. Run
  `pwsh -File tools/build-installer.ps1`; the result is in `artifacts/installer/`. It installs for the
  current user without administrator rights, with the CLI as an optional component (not on `PATH`).
  Uninstall removes the toast app ID and the start-with-Windows entry, and asks before deleting the
  history and settings (default: keep; a silent uninstall always keeps them). Setup and uninstall
  do not go on while the app runs (the mutex of `SingleInstance`): quit it from the tray first.
- Licence notices: `tools/build-notices.ps1` collects the texts of every shipped package into
  `THIRD-PARTY-NOTICES.txt`, which the installer puts next to the app. Texts that a package lacks are
  in `installer/licenses/`. A new package with no text stops the installer build.
- Also: GitHub Releases, then winget.
