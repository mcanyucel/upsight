# Protocol notes

Everything here comes from probing one real unit (the "reference UPS") on 2026-11-27, plus public
knowledge of the Megatec protocol and NUT's drivers. Items marked **(unverified)** still need to be
checked against NUT source or hardware.

## Reference UPS

| Property | Value |
|---|---|
| Model | Makelsan Lion 1500 VA / 900 W, line-interactive, simulated sine, 2 × 12 V 9 Ah |
| USB VID / PID | `0x0001` / `0x0000` (generic chip, also seen in other brands) |
| Manufacturer string | none (`HidD_GetManufacturerString` fails with error 87) |
| Product string | `MEC0003` |
| Windows driver | `HidUsb` (generic). **No** `Win32_Battery`, no HID Power Device |
| HID top-level collection | UsagePage `0x0086`, Usage `0x0004` (not the standard Power Device page `0x0084`) |
| Report lengths | Input 9 bytes, Output 0, Feature 16 |
| Firmware (from `I` query) | `V3.8` |

Output report length 0 means the "Cypress-style" method (send command as an output report, read input
reports) is **not** available on this unit. That method was not tried.

## Transport: commands as USB string descriptors

This chip does not accept commands through normal HID reports. Instead, each Megatec command is mapped
to a **USB string descriptor index**. Reading the string descriptor at that index executes the command
and returns its reply. NUT calls this approach the `krauler` subdriver (also related: `fabula`,
`hunnox`).

On Windows this works with `HidD_GetIndexedString(handle, index, buffer, length)` on a handle opened
with **zero access rights** (`CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, ...)`). No
read/write access or driver change is needed.

Device path format (Windows):

```
\\?\HID#VID_0001&PID_0000#<instance>#{4d1e55b2-f16f-11cf-88cb-001111000030}
```

The GUID is the HID device interface class. `<instance>` comes from the PnP instance ID
(`HID\VID_0001&PID_0000\<instance>`).

The reply is a UTF-16 string from the descriptor, null-terminated. The first character is the Megatec
reply prefix (`(` for status, `#` for info/rating). **Every reply ends with a carriage return
(`\r`)**, the usual Megatec terminator; the info and rating replies also have trailing spaces before
it. (The first PowerShell probe hid the `\r`, because it printed the reply as is; `upsight probe`
shows it escaped.)

### Index map

| Index | Megatec command | Meaning | Status |
|---|---|---|---|
| 3 (`0x03`) | `Q1` | Status query | **Confirmed, safe** |
| 12 (`0x0C`) | `I` | UPS information | **Confirmed, safe** |
| 13 (`0x0D`) | `F` | UPS rating | **Confirmed, safe** |
| 4 (`0x04`) | `T` | 10-second battery test | **Do not read** (unverified mapping) |
| 7 (`0x07`) | `Q` | Toggle beeper | **Do not read** (unverified mapping) |
| 11 (`0x0B`) | `C` / `CT` | Cancel shutdown / test | **Do not read** (unverified mapping) |
| 20 (`0x14`) | `TL` | Battery test until low | **Do not read** (unverified mapping) |

The non-query rows are recalled from NUT's `krauler` command table and must be verified against NUT
source before any of them is used. Until then, **only indices 3, 12 and 13 may be read on real
hardware.** Index 0 (language IDs) and the standard product string are also safe. See
[SAFETY.md](SAFETY.md).

## `Q1`: status

Captured replies (unit idle, mains present, battery full). The field table below uses the first one.

```
(222.0 000.0 222.0 015 50.0 27.5 29.0 00001000\r     PowerShell probe, 2026-11-27
(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r     upsight probe, 2026-11-27
```

`\r` stands for the carriage return character here and in the captures below.

Format: `(MMM.M NNN.N PPP.P QQQ RR.R SS.S TT.T b7b6b5b4b3b2b1b0`

| Field | Captured | Meaning |
|---|---|---|
| `MMM.M` | `222.0` | Input voltage (V) |
| `NNN.N` | `000.0` | Input fault voltage (V): last abnormal input voltage seen |
| `PPP.P` | `222.0` | Output voltage (V) |
| `QQQ` | `015` | Output load (% of rated capacity) |
| `RR.R` | `50.0` | Input frequency (Hz) |
| `SS.S` | `27.5` | Battery voltage (V). Here the **total** for a 24 V pack. Some units report per-cell (~2.2 V) instead, so the parser must handle both |
| `TT.T` | `29.0` | Temperature (°C) |
| bits | `00001000` | Status flags, see below |

Status bits (left to right = b7 to b0):

| Bit | Meaning when `1` | Captured |
|---|---|---|
| b7 | Utility (mains) fail: running on battery | 0 |
| b6 | Battery low | 0 |
| b5 | Bypass / boost or buck (AVR) active | 0 |
| b4 | UPS failed | 0 |
| b3 | UPS type is standby / line-interactive (`0` = online) | **1** |
| b2 | Self-test in progress | 0 |
| b1 | Shutdown active | 0 |
| b0 | Beeper on | 0 |

Observed load behaviour on the reference system (PC plus two monitors): about 15 % idle, and 3 of 5
bars on the UPS LCD under a sustained ~125 W CPU stress test.

### On battery (reference unit)

Captured with `upsight dump -n 120 -i 1` while the mains plug was pulled for about 48 s (load: PC and
one monitor). The full file is `tests/recordings/reference-unplug-2026-11-30.json`.

```
(228.0 000.0 227.0 011 50.0 27.1 29.0 00001000\r     on mains, just before the cut     (reading 26)
(000.0 000.0 220.0 014 00.0 26.3 29.0 10001000\r     first reading on battery          (reading 27)
(000.0 000.0 220.0 027 00.0 25.0 29.0 10001000\r     last reading on battery           (reading 74)
(000.0 000.0 220.0 026 50.0 25.4 29.0 00001000\r     first reading after mains is back (reading 75)
(227.0 000.0 227.0 011 49.8 25.7 29.0 00001000\r     first full mains reading          (reading 78)
```

- b7 is set, input voltage and frequency read `000.0` and `00.0`, and output is a fixed `220.0`
  (an inverter set point, not a measurement).
- Load rose from 14 % to 27 %. The battery fell from 27.1 V to about 25.0 V in 48 s and was charging
  again afterwards (26.6 V after another 45 s).
- The input fault voltage `NNN.N` stayed `000.0` throughout: this unit does not record the outage there.
- Temperature read `29.0` in every reply of every capture so far; it is probably a fixed value.
- No other flag changed. Battery low (b6) and AVR (b5) have not been captured yet.

**The chip caches its reply.** Every reply took 1 to 2 ms and none failed at one read per second, but
the values change only every 3 to 4 s. Polling faster than about every 2 s gains nothing.

**Decide on-mains from the flag, not from the voltages.** The reply can be partly updated: for about
3 s after mains came back, b7 was clear and the frequency was 50.0, but the input still read `000.0`
and the output and load still showed the on-battery values. Never infer the power state from the
input voltage, and do not compare fields of one reply as if they were taken at the same moment.

## `I`: information

Captured: `#                           V3.8      \r`

Format: `#Company_Name(15) UPS_Model(10) Version(10)` (fixed widths). The reference unit leaves company
and model blank and reports only firmware `V3.8`. The app must not rely on these fields to identify the
UPS.

## `F`: rating

Captured: `#   .   .  24.00   . \r`

Format: `#MMM.M QQQ SS.SS RR.R` (rated voltage, rated current, battery voltage, frequency). The reference
unit only fills in the battery voltage (24.00 V nominal). The user must be able to enter the rating
(VA / W) manually, so load % can be shown in watts.

## Parser requirements

- Tolerate blank or `.`-only fields (as in `F` above) and return null instead of throwing.
- Tolerate missing or extra whitespace, a trailing `\r`, and stray null characters.
- Keep the raw reply string with every sample, for diagnostics.
- Detect per-cell vs total battery voltage (heuristic: below ~3 V means per-cell, multiply by the cell
  count derived from the nominal voltage).
- Treat a reply that does not start with the expected prefix as a communication error, not as data.

## Other variants to support later

| Variant | Mechanism | Notes |
|---|---|---|
| `krauler` / `fabula` / `hunnox` | String descriptor indices (this document) | Index maps differ slightly per variant |
| `cypress` | Command sent as HID output/feature report, reply read from input reports | Not usable on the reference unit (output report length 0) |
| Voltronic (`0665:5161`) | Similar Q1/QPI family | Common in other budget brands |
| NUT network protocol | Plain text over TCP port 3493 | Gives access to every UPS that NUT supports |

## References

- NUT `nutdrv_qx` manual: <https://networkupstools.org/docs/man/nutdrv_qx.html>
- NUT issue about a generic `0001:0000` UPS: <https://github.com/networkupstools/nut/issues/2958>
- Megatec protocol: widely mirrored as "Megatec UPS protocol" (the original site is offline)
