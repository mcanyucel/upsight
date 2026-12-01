// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Monitoring;

/// <summary>The overall state of the UPS, as shown by the tray icon and the status badge.</summary>
public enum UpsState
{
    /// <summary>No reading yet.</summary>
    Unknown,

    /// <summary>Mains is present. Also during AVR, a self-test, or while the battery recharges.</summary>
    OnMains,

    /// <summary>Mains has failed; the UPS runs the load from its battery.</summary>
    OnBattery,

    /// <summary>On battery, and the UPS reports the battery as low: time to shut down.</summary>
    LowBattery,

    /// <summary>The UPS reports an internal failure, or that it is shutting down.</summary>
    Fault,

    /// <summary>The UPS has not answered for several readings in a row.</summary>
    CommLost,
}
