// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace UPSight.Core.History;

/// <summary>
/// Writes readings as CSV (RFC 4180: comma separated, CRLF line ends, a header row). The format is
/// the same on every machine: a decimal point and invariant numbers whatever the user's language,
/// and times as ISO 8601 local time with its UTC offset. A failed reading has empty values.
/// </summary>
public static class HistoryCsv
{
    public const string Header =
        "time,state,input_v,input_fault_v,output_v,load_pct,frequency_hz,battery_v,temperature_c,flags";

    /// <summary>Writes the header and one row per reading.</summary>
    /// <param name="zone">The time zone of the times, normally <see cref="TimeZoneInfo.Local"/>.</param>
    public static void Write(TextWriter writer, IEnumerable<HistorySample> samples, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(zone);
        writer.NewLine = "\r\n";
        writer.WriteLine(Header);
        foreach (HistorySample sample in samples)
        {
            writer.WriteLine(Row(sample, zone));
        }
    }

    private static string Row(HistorySample sample, TimeZoneInfo zone) => string.Join(
        ',',
        TimeZoneInfo.ConvertTime(sample.At, zone).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
        sample.State.ToString(),
        Number(sample.InputVoltage),
        Number(sample.InputFaultVoltage),
        Number(sample.OutputVoltage),
        Number(sample.LoadPercent),
        Number(sample.InputFrequency),
        Number(sample.BatteryVoltage),
        Number(sample.Temperature),
        // b7 first, as the UPS sends them (see docs/PROTOCOL.md).
        sample.Flags is { } flags ? Convert.ToString((byte)flags, 2).PadLeft(8, '0') : string.Empty);

    private static string Number(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
}
