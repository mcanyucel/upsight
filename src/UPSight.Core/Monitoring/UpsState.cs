// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Monitoring;

/// <summary>The overall state of the UPS, as shown by the tray icon and the status badge.</summary>
/// <remarks>The history database stores these numbers: never renumber them, only add new ones.</remarks>
public enum UpsState
{
    /// <summary>No reading yet.</summary>
    Unknown = 0,

    /// <summary>Mains is present. Also during AVR, a self-test, or while the battery recharges.</summary>
    OnMains = 1,

    /// <summary>Mains has failed; the UPS runs the load from its battery.</summary>
    OnBattery = 2,

    /// <summary>On battery, and the UPS reports the battery as low: time to shut down.</summary>
    LowBattery = 3,

    /// <summary>The UPS reports an internal failure, or that it is shutting down.</summary>
    Fault = 4,

    /// <summary>The UPS has not answered for several readings in a row.</summary>
    CommLost = 5,
}
