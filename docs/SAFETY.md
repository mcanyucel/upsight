# Safety rules for hardware access

A UPS powers the computer you are developing on. On these chips, reading the wrong USB string
descriptor can **execute a command**: a battery test, beeper toggle, or worse. A bad command could
cut power to the development machine or to a user's PC.

## Rules

1. **Allow-list, not deny-list.** The transport layer exposes a fixed set of named queries (`Status`,
   `Info`, `Rating`), each mapped to a known-safe index. There is no public API that takes a raw index or
   raw command string.
2. **Only indices 3, 12 and 13** (plus 0 and the standard product string) may be read on real hardware
   until another mapping has been verified against NUT source **and** tested by someone with the
   hardware, a saved session, and the UPS on a sacrificial load.
3. **No write commands in v1.** No battery test, no beeper control, no UPS shutdown or restart commands.
   UPSight shuts down the *computer*, never the UPS.
4. **Never scan indices** to "discover" commands, not even in a diagnostics tool.
5. **Computer shutdown must be:**
   - opt-in (off by default),
   - delayed with a visible countdown that can be cancelled,
   - based on a sustained condition (for example on battery for N minutes, or battery-low seen in K
     consecutive polls), never on a single sample,
   - testable in a dry-run mode that only logs and notifies,
   - suppressed when communication with the UPS is lost (a lost USB connection is not a power cut).
6. **Polling rate:** no faster than once per second. Default 2 to 5 seconds. These chips are slow and
   some lock up when hammered.
7. **Before testing on hardware** during development: save your work, and ideally run the UPS on a
   load other than the development machine.
