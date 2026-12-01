// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Protocol;

namespace UPSight.Core.Monitoring;

/// <summary>A change from one <see cref="UpsState"/> to another.</summary>
public sealed record UpsStateChange(UpsState From, UpsState To);

/// <summary>
/// Follows the UPS state from one reading to the next. It decides from the status flags only,
/// never from the voltages (see "Decide on-mains from the flag" in docs/PROTOCOL.md).
/// </summary>
/// <remarks>Not thread-safe: feed it from one poll loop.</remarks>
public sealed class UpsStateTracker
{
    private readonly int _failuresBeforeCommLost;
    private int _failures; // failed readings in a row

    /// <param name="failuresBeforeCommLost">
    /// How many failed readings in a row mean <see cref="UpsState.CommLost"/>. Fewer keep the last
    /// state, so a single missed reply does not raise an alarm.
    /// </param>
    public UpsStateTracker(int failuresBeforeCommLost = 3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(failuresBeforeCommLost, 1);
        _failuresBeforeCommLost = failuresBeforeCommLost;
    }

    /// <summary>The current state: <see cref="UpsState.Unknown"/> until the first reading.</summary>
    public UpsState State { get; private set; } = UpsState.Unknown;

    /// <summary>A good reading. Returns the change it caused, or null if the state stayed the same.</summary>
    public UpsStateChange? Observe(UpsStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        _failures = 0;
        return MoveTo(FromFlags(status.Flags));
    }

    /// <summary>A failed reading: no answer, or a reply that did not parse.</summary>
    public UpsStateChange? ObserveFailure()
    {
        _failures++;
        return _failures >= _failuresBeforeCommLost ? MoveTo(UpsState.CommLost) : null;
    }

    /// <summary>The state that the flags of one reply stand for. The worst condition wins.</summary>
    public static UpsState FromFlags(UpsStatusFlags flags)
    {
        bool onBattery = flags.HasFlag(UpsStatusFlags.UtilityFail);

        if (flags.HasFlag(UpsStatusFlags.UpsFailed) || flags.HasFlag(UpsStatusFlags.ShutdownActive))
        {
            return UpsState.Fault;
        }

        if (onBattery && flags.HasFlag(UpsStatusFlags.BatteryLow))
        {
            return UpsState.LowBattery;
        }

        // A self-test switches a standby UPS to its battery: that is not a power cut.
        if (onBattery && !flags.HasFlag(UpsStatusFlags.TestInProgress))
        {
            return UpsState.OnBattery;
        }

        return UpsState.OnMains;
    }

    private UpsStateChange? MoveTo(UpsState next)
    {
        if (next == State)
        {
            return null;
        }

        var change = new UpsStateChange(State, next);
        State = next;
        return change;
    }
}
