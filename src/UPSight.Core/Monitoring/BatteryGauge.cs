// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Protocol;

namespace UPSight.Core.Monitoring;

/// <summary>A rough battery level. Q1 reports only a voltage, so there is no precise percentage.</summary>
public enum BatteryLevel
{
    /// <summary>Not enough data: no battery voltage, or no nominal voltage to compare it with.</summary>
    Unknown,

    /// <summary>The UPS says the battery is low (b6), or the voltage is below the low threshold.</summary>
    Low,

    /// <summary>Between low and full. On mains this usually means the battery is charging.</summary>
    Ok,

    /// <summary>At float charge on mains, or still near full on battery.</summary>
    Full,
}

/// <summary>Estimates <see cref="BatteryLevel"/> from one status reading.</summary>
/// <remarks>
/// Works per lead-acid cell (2 V nominal), so the same thresholds fit 12, 24 or 48 V packs and units
/// that report the voltage per cell. The flags decide on mains or on battery, never the input voltage.
/// The thresholds are a first guess from the reference unit (docs/PROTOCOL.md): tune them with
/// more captures.
/// </remarks>
public static class BatteryGauge
{
    /// <summary>Full on mains: 26.8 V on a 24 V pack. The reference unit floats at 27.1 to 27.5 V.</summary>
    public const double FullPerCellOnMains = 2.23;

    /// <summary>Full on battery, under load: 25.6 V on a 24 V pack (12.8 V per 12 V block).</summary>
    public const double FullPerCellOnBattery = 2.13;

    /// <summary>Low: 23.0 V on a 24 V pack (11.5 V per 12 V block).</summary>
    public const double LowPerCell = 1.92;

    // Below this the UPS reports the voltage per cell, not for the pack (docs/PROTOCOL.md).
    private const double PerCellReportLimit = 3.0;

    /// <param name="status">The reading.</param>
    /// <param name="nominalVoltage">The pack's nominal voltage from the F reply (24.00 on the reference unit), or null.</param>
    public static BatteryLevel Estimate(UpsStatus status, double? nominalVoltage)
    {
        ArgumentNullException.ThrowIfNull(status);

        // The UPS knows best: it also uses this flag to decide when to turn itself off.
        if (status.Flags.HasFlag(UpsStatusFlags.BatteryLow))
        {
            return BatteryLevel.Low;
        }

        if (PerCell(status.BatteryVoltage, nominalVoltage) is not { } cell)
        {
            return BatteryLevel.Unknown;
        }

        if (cell < LowPerCell)
        {
            return BatteryLevel.Low;
        }

        double full = status.Flags.HasFlag(UpsStatusFlags.UtilityFail) ? FullPerCellOnBattery : FullPerCellOnMains;
        return cell >= full ? BatteryLevel.Full : BatteryLevel.Ok;
    }

    private static double? PerCell(double? volts, double? nominalVoltage)
    {
        if (volts is not { } value || value <= 0)
        {
            return null;
        }

        if (value < PerCellReportLimit)
        {
            return value;
        }

        if (nominalVoltage is not { } nominal || nominal < 2)
        {
            return null;
        }

        return value / (nominal / 2);
    }
}
