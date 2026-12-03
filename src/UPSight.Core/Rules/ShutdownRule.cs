// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Core.Settings;

namespace UPSight.Core.Rules;

/// <summary>Why a shutdown countdown started.</summary>
public enum ShutdownReason
{
    /// <summary>On battery for the set time.</summary>
    OnBatteryTooLong,

    /// <summary>The set number of readings in a row said the battery is low.</summary>
    LowBattery,
}

/// <summary>Why a countdown stopped before its end.</summary>
public enum CountdownStop
{
    /// <summary>Mains came back.</summary>
    PowerBack,

    /// <summary>The user cancelled it.</summary>
    Cancelled,

    /// <summary>The UPS stopped answering: a lost USB connection is not a power cut.</summary>
    CommLost,

    /// <summary>The rule was turned off in the settings.</summary>
    Disabled,
}

/// <summary>A running countdown.</summary>
public sealed record ShutdownCountdown(ShutdownReason Reason, DateTimeOffset EndsAt);

/// <summary>Something the shutdown rule did, for the app to show or carry out.</summary>
public abstract record ShutdownEvent;

/// <summary>A countdown started: show it, with a way to cancel.</summary>
public sealed record CountdownStarted(ShutdownCountdown Countdown) : ShutdownEvent;

/// <summary>The countdown stopped before its end.</summary>
public sealed record CountdownStopped(CountdownStop Why) : ShutdownEvent;

/// <summary>The countdown ended: shut down now, or in <see cref="ShutdownMode.DryRun"/> only say so.</summary>
public sealed record ShutdownDue(ShutdownReason Reason, ShutdownMode Mode) : ShutdownEvent;

/// <summary>
/// The shutdown rule (docs/SAFETY.md, docs/ARCHITECTURE.md). The countdown starts after
/// <see cref="ShutdownSettings.OnBatteryFor"/> on battery, or after
/// <see cref="ShutdownSettings.LowBatteryReadings"/> readings in a row with the battery low
/// (<see cref="BatteryGauge"/>: the UPS's b6 flag, or the voltage). It stops when mains comes back,
/// when the UPS stops answering, when the rule is turned off, or when the user cancels it.
/// </summary>
/// <remarks>
/// <para>
/// Pure: no clock, no OS. It goes by the readings' times and the times given to <see cref="Tick"/>,
/// and only says what is due; the app carries it out.
/// </para>
/// <para>
/// An outage lasts from the first reading on battery (b7 without a self-test) to the first good
/// reading on mains. A failed reading tells nothing about the power or the battery: it neither ends
/// the outage nor breaks the low-battery run. <see cref="UpsState.CommLost"/> stops a countdown and
/// breaks the run, but the outage keeps its start, so the on-battery timer still counts from it.
/// Mains that comes back for a single reading ends the outage; the low-battery trigger still covers
/// mains that keeps failing.
/// </para>
/// <para>
/// Cancel: the on-battery timer does not start again in the same outage, and the low-battery run
/// starts again from zero. Low battery can still start one more countdown; once a low-battery
/// countdown is cancelled, nothing more starts in that outage.
/// </para>
/// <para>Not thread-safe: use it from one loop.</para>
/// </remarks>
public sealed class ShutdownRule
{
    private readonly double? _nominalBatteryVoltage;
    private DateTimeOffset? _outageSince;
    private int _lowReadings;
    private bool _timerSpent; // cancelled (or due) once in this outage
    private bool _lowSpent;
    private bool _lastReadingGood;

    /// <param name="nominalBatteryVoltage">The pack's nominal voltage from the F reply, for the gauge; or null.</param>
    public ShutdownRule(double? nominalBatteryVoltage)
    {
        _nominalBatteryVoltage = nominalBatteryVoltage;
    }

    /// <summary>The running countdown, or null.</summary>
    public ShutdownCountdown? Countdown { get; private set; }

    /// <summary>When the current outage began, or null on mains.</summary>
    public DateTimeOffset? OutageSince => _outageSince;

    /// <summary>Takes a reading. Returns what it started, stopped or made due, or null.</summary>
    public ShutdownEvent? Observe(UpsSample sample, ShutdownSettings settings)
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(settings);
        _lastReadingGood = sample.Status is not null;

        if (sample.State == UpsState.CommLost)
        {
            _lowReadings = 0;
            return Stop(CountdownStop.CommLost);
        }

        if (sample.Status is { } status)
        {
            if (!OnBattery(status.Flags))
            {
                _outageSince = null;
                _lowReadings = 0;
                _timerSpent = false;
                _lowSpent = false;
                return Stop(CountdownStop.PowerBack);
            }

            _outageSince ??= sample.At;
            _lowReadings = BatteryGauge.Estimate(status, _nominalBatteryVoltage) == BatteryLevel.Low ? _lowReadings + 1 : 0;
        }

        if (settings.Mode == ShutdownMode.Off)
        {
            return Stop(CountdownStop.Disabled);
        }

        if (Countdown is not null)
        {
            return Tick(sample.At, settings);
        }

        if (_outageSince is not { } since || !_lastReadingGood)
        {
            return null;
        }

        if (!_lowSpent && _lowReadings >= settings.LowBatteryReadings)
        {
            return Start(ShutdownReason.LowBattery, sample.At, settings);
        }

        if (!_timerSpent && sample.At - since >= settings.OnBatteryFor)
        {
            return Start(ShutdownReason.OnBatteryTooLong, sample.At, settings);
        }

        return null;
    }

    /// <summary>
    /// Checks the countdown at <paramref name="now"/>, such as once a second. Returns
    /// <see cref="ShutdownDue"/> once it has ended, if the latest reading was good: after a failed
    /// one it waits for the next reading, which either confirms the outage or stops the countdown.
    /// </summary>
    public ShutdownEvent? Tick(DateTimeOffset now, ShutdownSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (Countdown is not { } countdown || now < countdown.EndsAt || !_lastReadingGood || settings.Mode == ShutdownMode.Off)
        {
            return null;
        }

        Countdown = null;
        _timerSpent = true;
        _lowSpent = true; // once due, nothing more in this outage (in a dry run too)
        return new ShutdownDue(countdown.Reason, settings.Mode);
    }

    /// <summary>The user cancels the countdown. Returns null if none was running.</summary>
    public ShutdownEvent? Cancel()
    {
        if (Countdown is not { } countdown)
        {
            return null;
        }

        _timerSpent = true;
        _lowReadings = 0;
        if (countdown.Reason == ShutdownReason.LowBattery)
        {
            _lowSpent = true;
        }

        return Stop(CountdownStop.Cancelled);
    }

    // On battery as the state tracker sees it: b7, except during a self-test.
    private static bool OnBattery(UpsStatusFlags flags) =>
        flags.HasFlag(UpsStatusFlags.UtilityFail) && !flags.HasFlag(UpsStatusFlags.TestInProgress);

    private CountdownStarted Start(ShutdownReason reason, DateTimeOffset at, ShutdownSettings settings)
    {
        Countdown = new ShutdownCountdown(reason, at + settings.Countdown);
        return new CountdownStarted(Countdown);
    }

    private CountdownStopped? Stop(CountdownStop why)
    {
        if (Countdown is null)
        {
            return null;
        }

        Countdown = null;
        return new CountdownStopped(why);
    }
}
