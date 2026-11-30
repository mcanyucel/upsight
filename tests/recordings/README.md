# Recordings

Dump files (`upsight dump`, format `upsight-dump/1`) captured from real UPS units. Play one back
with `upsight watch --replay <file>`; tests can load them with `RecordingJson.Read` and
`MockTransport.FromRecording`.

## reference-unplug-2026-11-30.json

The reference UPS (Makelsan Lion 1500 VA, firmware V3.8), captured with
`upsight dump -n 120 -i 1` while the mains plug was pulled for about 48 s.

- Load: the development PC and one monitor.
- On mains until about 27 s, on battery until about 75 s, then on mains again. No errors.
- On battery: flag b7 set, input and frequency `000.0`/`00.0`, output a fixed `220.0`, load 14 % rising
  to 27 %, battery 27.1 V falling to about 25.0 V.
- The values change only every 3 to 4 s, although they were read every second.
- The first reading after mains came back has b7 cleared and frequency 50.0, but input still
  `000.0`.
- After mains came back, the battery voltage rose from 25.4 to 26.6 V by the end (charging). The UPS's
  own panel showed full battery while on battery and 1 bar after replugging.
