// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.History;
using UPSight.Core.Monitoring;

namespace UPSight.Core.Tests.History;

public sealed class HistoryRangeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(HistoryRange.TenMinutes, false)]
    [InlineData(HistoryRange.OneHour, false)]
    [InlineData(HistoryRange.OneDay, false)]
    [InlineData(HistoryRange.SevenDays, true)]
    public void Only_ranges_past_a_day_use_the_minute_summaries(HistoryRange range, bool usesMinutes)
    {
        Assert.Equal(usesMinutes, range.UsesMinutes());
    }

    [Fact]
    public void Lists_every_range_shortest_first()
    {
        Assert.Equal(Enum.GetValues<HistoryRange>(), HistoryRanges.All);
        Assert.Equal(HistoryRanges.All.OrderBy(range => range.Duration()), HistoryRanges.All);
    }

    [Fact]
    public void A_power_cut_with_low_battery_is_one_period()
    {
        HistoryEvent[] events =
        [
            Change(0, UpsState.Unknown, UpsState.OnMains),
            Change(10, UpsState.OnMains, UpsState.OnBattery),
            Change(20, UpsState.OnBattery, UpsState.LowBattery),
            Change(30, UpsState.LowBattery, UpsState.OnMains),
        ];

        Assert.Equal([(At(10), At(30))], HistoryRanges.OnBatteryPeriods(events, T0, At(60)));
    }

    [Fact]
    public void Clips_periods_to_the_range()
    {
        HistoryEvent[] events =
        [
            Change(0, UpsState.OnMains, UpsState.OnBattery), // the one before the range
            Change(20, UpsState.OnBattery, UpsState.OnMains),
            Change(40, UpsState.OnMains, UpsState.OnBattery),
        ];

        Assert.Equal([(At(10), At(20)), (At(40), At(50))], HistoryRanges.OnBatteryPeriods(events, At(10), At(50)));
    }

    [Fact]
    public void Drops_a_period_that_ended_before_the_range()
    {
        HistoryEvent[] events =
        [
            Change(0, UpsState.OnMains, UpsState.OnBattery),
            Change(5, UpsState.OnBattery, UpsState.OnMains),
        ];

        Assert.Empty(HistoryRanges.OnBatteryPeriods(events, At(10), At(50)));
    }

    [Fact]
    public void An_app_restart_ends_a_period_left_open()
    {
        HistoryEvent[] events =
        [
            Change(10, UpsState.OnMains, UpsState.OnBattery),
            Change(30, UpsState.Unknown, UpsState.OnMains), // the app was not running in between
            Change(40, UpsState.OnMains, UpsState.OnBattery),
            Change(50, UpsState.Unknown, UpsState.OnBattery),
        ];

        Assert.Equal(
            [(At(10), At(30)), (At(40), At(50)), (At(50), At(60))],
            HistoryRanges.OnBatteryPeriods(events, T0, At(60)));
    }

    [Fact]
    public void Faults_and_lost_contact_are_not_battery_periods()
    {
        HistoryEvent[] events =
        [
            Change(10, UpsState.OnMains, UpsState.Fault),
            Change(20, UpsState.Fault, UpsState.CommLost),
            Change(30, UpsState.CommLost, UpsState.OnMains),
        ];

        Assert.Empty(HistoryRanges.OnBatteryPeriods(events, T0, At(60)));
    }

    private static DateTimeOffset At(int second) => T0.AddSeconds(second);

    private static HistoryEvent Change(int second, UpsState from, UpsState to) => new(At(second), from, to);
}
