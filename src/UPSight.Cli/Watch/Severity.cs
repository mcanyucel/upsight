// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Cli.Watch;

/// <summary>How much a line in <c>upsight watch</c> needs attention. Picks its colour.</summary>
internal enum Severity
{
    /// <summary>On mains, nothing to report. Green.</summary>
    Ok,

    /// <summary>Worth knowing but normal, such as AVR or a self-test. Cyan.</summary>
    Notice,

    /// <summary>Running on battery, or the battery is low while on mains. Yellow.</summary>
    Warning,

    /// <summary>Needs attention: low battery on battery, UPS fault, shutdown, communication error. Red.</summary>
    Error,
}
