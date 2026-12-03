// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.Core.Tests.History;

public sealed class HistoryCsvTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 11, 16, 49, 463, TimeSpan.Zero);

    private static readonly TimeZoneInfo Istanbul =
        TimeZoneInfo.CreateCustomTimeZone("Test+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");

    [Fact]
    public void Writes_a_header_and_one_row_per_reading_with_crlf()
    {
        HistorySample[] samples =
        [
            new(T0, UpsState.OnMains, 227.0, 0.0, 227.0, 13, 49.9, 27.1, 29.0, UpsStatusFlags.StandbyType),
            new(T0.AddSeconds(2), UpsState.CommLost, null, null, null, null, null, null, null, null),
            new(T0.AddSeconds(4), UpsState.OnBattery, 0.0, 0.0, 220.0, 20, 0.0, 25.85, 29.0, UpsStatusFlags.UtilityFail | UpsStatusFlags.StandbyType),
        ];
        StringWriter writer = new();

        HistoryCsv.Write(writer, samples, Istanbul);

        Assert.Equal(
            "time,state,input_v,input_fault_v,output_v,load_pct,frequency_hz,battery_v,temperature_c,flags\r\n" +
            "2026-12-03T14:16:49+03:00,OnMains,227,0,227,13,49.9,27.1,29,00001000\r\n" +
            "2026-12-03T14:16:51+03:00,CommLost,,,,,,,,\r\n" +
            "2026-12-03T14:16:53+03:00,OnBattery,0,0,220,20,0,25.85,29,10001000\r\n",
            writer.ToString());
    }

    [Fact]
    public void Uses_a_decimal_point_whatever_the_language()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR"); // a decimal comma
        try
        {
            HistorySample sample = new(T0, UpsState.OnMains, 227.5, null, null, null, 49.9, null, null, null);
            StringWriter writer = new();

            HistoryCsv.Write(writer, [sample], Istanbul);

            Assert.EndsWith(",OnMains,227.5,,,,49.9,,,\r\n", writer.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Writes_only_the_header_for_no_readings()
    {
        StringWriter writer = new();

        HistoryCsv.Write(writer, [], Istanbul);

        Assert.Equal(HistoryCsv.Header + "\r\n", writer.ToString());
    }
}
