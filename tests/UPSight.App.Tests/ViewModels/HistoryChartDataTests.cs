// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.App.ViewModels;
using UPSight.Core.History;
using UPSight.Core.Monitoring;

namespace UPSight.App.Tests.ViewModels;

public sealed class HistoryChartDataTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(25);

    [Fact]
    public void Breaks_the_line_where_readings_are_missing()
    {
        HistorySample[] samples = [Reading(0, 228), Reading(2, 229), Reading(60, 230)];

        HistoryChartData data = HistoryChartData.FromSamples(samples, [], T0, T0.AddMinutes(10), Gap);

        Assert.False(data.Summarized);
        Assert.Equal([Time(0), Time(2), Time(31), Time(60)], data.Times);
        Assert.Equal([228, 229, double.NaN, 230], data.InputVoltage.Values);
        Assert.True(double.IsNaN(data.Temperature.Values[2]));
        Assert.Null(data.InputVoltage.Min);
    }

    [Theory]
    [InlineData(2, 10)] // never less than 10 s
    [InlineData(10, 25)]
    [InlineData(60, 150)]
    public void A_gap_is_two_and_a_half_poll_intervals(int pollSeconds, int gapSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(gapSeconds), HistoryChartData.SampleGapFor(TimeSpan.FromSeconds(pollSeconds)));
    }

    [Fact]
    public void A_failed_reading_has_no_values()
    {
        HistorySample failed = new(T0.AddSeconds(2), UpsState.CommLost, null, null, null, null, null, null, null, null);

        HistoryChartData data = HistoryChartData.FromSamples([Reading(0, 228), failed], [], T0, T0.AddMinutes(10), Gap);

        Assert.Equal([228, double.NaN], data.InputVoltage.Values);
        Assert.Equal([13, double.NaN], data.LoadPercent.Values);
    }

    [Fact]
    public void Summaries_have_min_and_max_and_sit_in_the_middle_of_their_minute()
    {
        MinuteSummary[] minutes =
        [
            Minute(0, new ValueSummary(220, 225, 230)),
            Minute(1, null),
            Minute(5, new ValueSummary(221, 222, 223)), // minutes 2 to 4 are missing
        ];

        HistoryChartData data = HistoryChartData.FromMinutes(minutes, [], T0, T0.AddDays(7));

        Assert.True(data.Summarized);
        Assert.Equal([Time(30), Time(90), Time(210), Time(330)], data.Times);
        Assert.Equal([225, double.NaN, double.NaN, 222], data.InputVoltage.Values);
        Assert.Equal([220, double.NaN, double.NaN, 221], data.InputVoltage.Min!);
        Assert.Equal([230, double.NaN, double.NaN, 223], data.InputVoltage.Max!);
    }

    [Fact]
    public void Turns_state_changes_into_battery_bands_and_keeps_the_range()
    {
        HistoryEvent[] events =
        [
            new(T0.AddSeconds(10), UpsState.OnMains, UpsState.OnBattery),
            new(T0.AddSeconds(40), UpsState.OnBattery, UpsState.OnMains),
        ];

        HistoryChartData data = HistoryChartData.FromSamples([], events, T0, T0.AddMinutes(10), Gap);

        Assert.True(data.IsEmpty);
        Assert.Equal([(Time(10), Time(40))], data.OnBattery);
        Assert.Equal(Time(0), data.From);
        Assert.Equal(Time(600), data.To);
    }

    private static double Time(int second) => HistoryChartData.ToChartTime(T0.AddSeconds(second));

    private static HistorySample Reading(int second, double input) =>
        new(T0.AddSeconds(second), UpsState.OnMains, input, 0, 227, 13, 50, 27.1, 29, null);

    [Theory]
    [InlineData("HH:mm", "h:mm:ss tt", 14, 53, 0, "14:53")]
    [InlineData("HH:mm", "h:mm:ss tt", 14, 53, 30, "14:53:30")] // the short pattern, not the long one
    [InlineData("h:mm tt", "HH:mm:ss", 14, 53, 30, "2:53:30 PM")]
    [InlineData("h:mm tt", "HH:mm:ss", 0, 0, 0, "4 Dec")] // midnight: the date
    public void Labels_the_time_axis_in_the_short_time_format(string shortPattern, string longPattern, int hour, int minute, int second, string expected)
    {
        DateTimeFormatInfo format = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();
        format.ShortTimePattern = shortPattern;
        format.LongTimePattern = longPattern;

        Assert.Equal(expected, HistoryChartData.TimeLabel(new DateTime(2026, 12, 4, hour, minute, second), format));
    }

    private static MinuteSummary Minute(int minute, ValueSummary? input) =>
        new(T0.AddMinutes(minute), 30, input, input, input, input, input, input);
}
