// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Core.Protocol;

namespace UPSight.Cli.Watch;

/// <summary>
/// Turns status readings and errors into <c>upsight watch</c> lines. Pure functions, no console.
/// </summary>
/// <remarks>
/// Numbers always use a dot as the decimal separator, whatever the system language, so logs
/// look the same on every machine. Lines are plain ASCII ("C", "&lt;-"): when the output is
/// redirected, Windows encodes it with the console's old code page, which has no arrow.
/// </remarks>
internal static class StatusLine
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Flag changes worth a note, in the order they are listed: (bit, note when set, note when cleared).
    // b3 (UPS type) never changes and b0 (beeper setting) is noise, so they are left out.
    private static readonly (UpsStatusFlags Flag, string Set, string Cleared)[] Events =
    [
        (UpsStatusFlags.UtilityFail, "mains lost", "mains back"),
        (UpsStatusFlags.BatteryLow, "battery low", "battery no longer low"),
        (UpsStatusFlags.UpsFailed, "UPS fault", "UPS fault cleared"),
        (UpsStatusFlags.ShutdownActive, "shutdown active", "shutdown cancelled"),
        (UpsStatusFlags.TestInProgress, "self-test started", "self-test ended"),
        (UpsStatusFlags.BypassOrAvr, "AVR on", "AVR off"),
    ];

    /// <summary>The column titles, aligned with the values in <see cref="ForStatus"/>.</summary>
    public static string Header { get; } =
        Row("time", "input", "output", "load", "freq", "battery", "temp") + "state";

    /// <summary>Formats one status reading.</summary>
    /// <param name="time">When the reading was taken.</param>
    /// <param name="status">The parsed reading.</param>
    /// <param name="previous">
    /// The flags of the last good reading, or null if there is none yet. Changes since then
    /// are added as a note, such as "mains lost".
    /// </param>
    /// <param name="recovered">True if the reading before this one was an error.</param>
    public static WatchLine ForStatus(DateTimeOffset time, UpsStatus status, UpsStatusFlags? previous, bool recovered = false)
    {
        ArgumentNullException.ThrowIfNull(status);

        string plain = Row(
            time.ToString("HH:mm:ss", Invariant),
            Number(status.InputVoltage, "V"),
            Number(status.OutputVoltage, "V"),
            Number(status.LoadPercent, "%"),
            Number(status.InputFrequency, "Hz"),
            Number(status.BatteryVoltage, "V"),
            Number(status.Temperature, "C"));

        (string state, Severity severity) = State(status.Flags);

        List<string> notes = [];
        if (recovered)
        {
            notes.Add("UPS answering again");
        }

        if (previous is { } before)
        {
            foreach ((UpsStatusFlags flag, string set, string cleared) in Events)
            {
                bool was = before.HasFlag(flag);
                bool now = status.Flags.HasFlag(flag);
                if (was != now)
                {
                    notes.Add(now ? set : cleared);
                }
            }
        }

        string highlighted = notes.Count == 0 ? state : $"{state}  <- {string.Join(", ", notes)}";
        return new WatchLine(plain, highlighted, severity);
    }

    /// <summary>Formats a failed reading: the UPS did not answer, or the reply did not parse.</summary>
    public static WatchLine ForError(DateTimeOffset time, string message) =>
        new(string.Empty, $"{time.ToString("HH:mm:ss", Invariant)}  error: {message}", Severity.Error);

    // The worst condition wins. A self-test switches a standby UPS to battery, so it comes
    // before "on battery" to avoid a false alarm.
    private static (string State, Severity Severity) State(UpsStatusFlags flags)
    {
        bool onBattery = flags.HasFlag(UpsStatusFlags.UtilityFail);

        if (flags.HasFlag(UpsStatusFlags.UpsFailed))
        {
            return ("UPS FAULT", Severity.Error);
        }

        if (flags.HasFlag(UpsStatusFlags.ShutdownActive))
        {
            return ("SHUTDOWN", Severity.Error);
        }

        if (onBattery && flags.HasFlag(UpsStatusFlags.BatteryLow))
        {
            return ("LOW BATTERY", Severity.Error);
        }

        if (flags.HasFlag(UpsStatusFlags.TestInProgress))
        {
            return ("self-test", Severity.Notice);
        }

        if (onBattery)
        {
            return ("ON BATTERY", Severity.Warning);
        }

        if (flags.HasFlag(UpsStatusFlags.BatteryLow))
        {
            return ("on mains, battery low", Severity.Warning);
        }

        if (flags.HasFlag(UpsStatusFlags.BypassOrAvr))
        {
            return ("on mains, AVR", Severity.Notice);
        }

        return ("on mains", Severity.Ok);
    }

    // One place sets the column widths, so the header and the values always line up.
    private static string Row(string time, string input, string output, string load, string freq, string battery, string temp) =>
        $"{time,-8}  {input,6}  {output,6}  {load,4}  {freq,6}  {battery,7}  {temp,6}  ";

    private static string Number(double? value, string unit) =>
        value is { } v ? v.ToString("0.0", Invariant) + unit : "--";

    private static string Number(int? value, string unit) =>
        value is { } v ? v.ToString(Invariant) + unit : "--";
}
