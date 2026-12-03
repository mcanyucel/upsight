// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Core.Rules;
using UPSight.Core.Settings;

namespace UPSight.Core.Tests.Rules;

public sealed class ShutdownRuleTests
{
    private const UpsStatusFlags Mains = UpsStatusFlags.StandbyType;
    private const UpsStatusFlags Battery = UpsStatusFlags.UtilityFail | UpsStatusFlags.StandbyType;
    private const UpsStatusFlags BatteryLow = Battery | UpsStatusFlags.BatteryLow;

    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    // The defaults (5 min, 5 readings, 60 s), but turned on.
    private static readonly ShutdownSettings On = new() { Mode = ShutdownMode.On };

    [Fact]
    public void Does_nothing_while_it_is_off()
    {
        ShutdownRule rule = new(24);
        ShutdownSettings off = new();

        Assert.Null(rule.Observe(Good(0, Mains), off));
        for (int second = 2; second <= 3600; second += 2)
        {
            Assert.Null(rule.Observe(Good(second, BatteryLow, 21.0), off));
        }

        Assert.Null(rule.Tick(T0.AddHours(2), off));
        Assert.Null(rule.Countdown);
    }

    [Fact]
    public void Starts_the_countdown_after_five_minutes_on_battery()
    {
        ShutdownRule rule = new(24);
        rule.Observe(Good(0, Mains), On);

        Assert.Null(rule.Observe(Good(10, Battery), On));
        Assert.Equal(T0.AddSeconds(10), rule.OutageSince);
        Assert.Null(rule.Observe(Good(309, Battery), On));

        ShutdownEvent? started = rule.Observe(Good(310, Battery), On);

        ShutdownCountdown countdown = new(ShutdownReason.OnBatteryTooLong, T0.AddSeconds(370));
        Assert.Equal(new CountdownStarted(countdown), started);
        Assert.Equal(countdown, rule.Countdown);
    }

    [Fact]
    public void Starts_the_countdown_after_five_low_readings_in_a_row()
    {
        ShutdownRule rule = new(24);
        rule.Observe(Good(0, Battery), On);

        for (int i = 1; i <= 4; i++)
        {
            Assert.Null(rule.Observe(Good(2 * i, BatteryLow), On));
        }

        Assert.Equal(
            new CountdownStarted(new ShutdownCountdown(ShutdownReason.LowBattery, T0.AddSeconds(70))),
            rule.Observe(Good(10, BatteryLow), On));
    }

    [Fact]
    public void A_reading_with_the_battery_not_low_breaks_the_run()
    {
        ShutdownRule rule = new(24);
        ObserveAll(rule, On, Good(0, BatteryLow), Good(2, BatteryLow), Good(4, BatteryLow), Good(6, BatteryLow));

        Assert.Null(rule.Observe(Good(8, Battery), On));
        ObserveAll(rule, On, Good(10, BatteryLow), Good(12, BatteryLow), Good(14, BatteryLow), Good(16, BatteryLow));

        Assert.Null(rule.Countdown);
    }

    [Fact]
    public void A_failed_reading_neither_counts_nor_breaks_the_run()
    {
        ShutdownRule rule = new(24);
        ObserveAll(rule, On, Good(0, BatteryLow), Good(2, BatteryLow), Good(4, BatteryLow), Good(6, BatteryLow));

        Assert.Null(rule.Observe(Failed(8, UpsState.LowBattery), On));

        Assert.IsType<CountdownStarted>(rule.Observe(Good(10, BatteryLow), On));
    }

    [Fact]
    public void A_battery_voltage_below_the_low_threshold_counts_as_low()
    {
        ShutdownRule rule = new(24);

        ObserveAll(rule, On, Good(0, Battery, 22.9), Good(2, Battery, 22.9), Good(4, Battery, 22.9), Good(6, Battery, 22.9));

        Assert.IsType<CountdownStarted>(rule.Observe(Good(8, Battery, 22.9), On));
        Assert.Equal(ShutdownReason.LowBattery, rule.Countdown?.Reason);
    }

    [Fact]
    public void A_low_battery_on_mains_is_charging_not_a_reason()
    {
        ShutdownRule rule = new(24);

        for (int second = 0; second <= 60; second += 2)
        {
            Assert.Null(rule.Observe(Good(second, Mains | UpsStatusFlags.BatteryLow, 22.0), On));
        }

        Assert.Null(rule.OutageSince);
    }

    [Fact]
    public void A_self_test_is_not_an_outage()
    {
        ShutdownRule rule = new(24);

        Assert.Null(rule.Observe(Good(0, Battery | UpsStatusFlags.TestInProgress), On));
        Assert.Null(rule.Observe(Good(600, Battery | UpsStatusFlags.TestInProgress), On));

        Assert.Null(rule.OutageSince);
    }

    [Fact]
    public void Shutdown_is_due_when_the_countdown_ends()
    {
        ShutdownRule rule = StartedByTimer(On); // ends at 370 s

        Assert.Null(rule.Tick(T0.AddSeconds(369.9), On));
        Assert.Equal(new ShutdownDue(ShutdownReason.OnBatteryTooLong, ShutdownMode.On), rule.Tick(T0.AddSeconds(370), On));

        Assert.Null(rule.Countdown);
        Assert.Null(rule.Tick(T0.AddSeconds(371), On)); // only once
    }

    [Fact]
    public void A_dry_run_says_when_it_would_shut_down_and_then_stays_quiet_for_the_outage()
    {
        ShutdownSettings dryRun = new() { Mode = ShutdownMode.DryRun };
        ShutdownRule rule = StartedByTimer(dryRun);

        Assert.Equal(new ShutdownDue(ShutdownReason.OnBatteryTooLong, ShutdownMode.DryRun), rule.Tick(T0.AddSeconds(370), dryRun));

        for (int second = 372; second <= 1200; second += 2)
        {
            Assert.Null(rule.Observe(Good(second, BatteryLow), dryRun));
        }
    }

    [Fact]
    public void The_readings_also_end_the_countdown()
    {
        ShutdownRule rule = StartedByTimer(On);

        Assert.Null(rule.Observe(Good(368, Battery), On));
        Assert.IsType<ShutdownDue>(rule.Observe(Good(370, Battery), On));
    }

    [Fact]
    public void After_a_failed_reading_the_end_waits_for_a_good_one()
    {
        ShutdownRule rule = StartedByTimer(On);
        rule.Observe(Failed(368, UpsState.OnBattery), On);

        Assert.Null(rule.Tick(T0.AddSeconds(371), On));

        Assert.IsType<ShutdownDue>(rule.Observe(Good(372, Battery), On));
    }

    [Fact]
    public void Mains_coming_back_stops_the_countdown_and_ends_the_outage()
    {
        ShutdownRule rule = StartedByTimer(On);

        Assert.Equal(new CountdownStopped(CountdownStop.PowerBack), rule.Observe(Good(330, Mains), On));
        Assert.Null(rule.OutageSince);

        // A new outage starts its own five minutes.
        rule.Observe(Good(400, Battery), On);
        Assert.Null(rule.Observe(Good(699, Battery), On));
        Assert.IsType<CountdownStarted>(rule.Observe(Good(700, Battery), On));
    }

    [Fact]
    public void A_lost_ups_stops_the_countdown_but_the_outage_keeps_its_start()
    {
        ShutdownRule rule = StartedByTimer(On);

        Assert.Equal(new CountdownStopped(CountdownStop.CommLost), rule.Observe(Failed(330, UpsState.CommLost), On));
        Assert.Null(rule.Tick(T0.AddSeconds(400), On));
        Assert.Null(rule.Observe(Failed(500, UpsState.CommLost), On));

        // Back, still on battery and long past five minutes: a new countdown at once.
        Assert.Equal(
            new CountdownStarted(new ShutdownCountdown(ShutdownReason.OnBatteryTooLong, T0.AddSeconds(562))),
            rule.Observe(Good(502, Battery), On));
    }

    [Fact]
    public void A_lost_ups_breaks_the_low_battery_run()
    {
        ShutdownRule rule = new(24);
        ObserveAll(rule, On, Good(0, BatteryLow), Good(2, BatteryLow), Good(4, BatteryLow), Good(6, BatteryLow));

        rule.Observe(Failed(8, UpsState.CommLost), On);

        Assert.Null(rule.Observe(Good(10, BatteryLow), On));
    }

    [Fact]
    public void After_a_cancel_the_timer_stays_quiet_but_low_battery_can_start_one_more()
    {
        ShutdownRule rule = StartedByTimer(On);

        Assert.Equal(new CountdownStopped(CountdownStop.Cancelled), rule.Cancel());
        Assert.Null(rule.Observe(Good(330, BatteryLow), On)); // the run starts again from zero
        ObserveAll(rule, On, Good(332, BatteryLow), Good(334, BatteryLow), Good(336, BatteryLow));

        Assert.Equal(
            new CountdownStarted(new ShutdownCountdown(ShutdownReason.LowBattery, T0.AddSeconds(398))),
            rule.Observe(Good(338, BatteryLow), On));
    }

    [Fact]
    public void After_cancelling_a_low_battery_countdown_nothing_more_starts_in_that_outage()
    {
        ShutdownRule rule = new(24);
        ObserveAll(rule, On, Good(0, BatteryLow), Good(2, BatteryLow), Good(4, BatteryLow), Good(6, BatteryLow), Good(8, BatteryLow));
        Assert.NotNull(rule.Countdown);

        rule.Cancel();

        for (int second = 10; second <= 1200; second += 2)
        {
            Assert.Null(rule.Observe(Good(second, BatteryLow), On));
        }
    }

    [Fact]
    public void Cancel_without_a_countdown_does_nothing()
    {
        ShutdownRule rule = new(24);
        rule.Observe(Good(0, Battery), On);

        Assert.Null(rule.Cancel());

        Assert.IsType<CountdownStarted>(rule.Observe(Good(300, Battery), On));
    }

    [Fact]
    public void Turning_the_rule_off_stops_the_countdown()
    {
        ShutdownRule rule = StartedByTimer(On);
        ShutdownSettings off = new();

        Assert.Equal(new CountdownStopped(CountdownStop.Disabled), rule.Observe(Good(330, Battery), off));
        Assert.Null(rule.Tick(T0.AddSeconds(400), off));
    }

    [Fact]
    public void Never_starts_on_a_failed_reading()
    {
        ShutdownRule rule = new(24);
        rule.Observe(Good(0, Battery), On);

        Assert.Null(rule.Observe(Failed(300, UpsState.OnBattery), On));

        Assert.IsType<CountdownStarted>(rule.Observe(Good(302, Battery), On));
    }

    [Fact]
    public void Follows_the_settings_as_they_change()
    {
        ShutdownRule rule = new(24);
        ShutdownSettings oneMinute = On with { OnBatteryFor = TimeSpan.FromMinutes(1), Countdown = TimeSpan.FromSeconds(15) };
        rule.Observe(Good(0, Battery), On);

        Assert.Equal(
            new CountdownStarted(new ShutdownCountdown(ShutdownReason.OnBatteryTooLong, T0.AddSeconds(75))),
            rule.Observe(Good(60, Battery), oneMinute));
    }

    // On battery from 10 s; the countdown starts at 310 s and ends at 370 s.
    private static ShutdownRule StartedByTimer(ShutdownSettings settings)
    {
        ShutdownRule rule = new(24);
        rule.Observe(Good(10, Battery), settings);
        Assert.IsType<CountdownStarted>(rule.Observe(Good(310, Battery), settings));
        return rule;
    }

    private static void ObserveAll(ShutdownRule rule, ShutdownSettings settings, params UpsSample[] samples)
    {
        foreach (UpsSample sample in samples)
        {
            rule.Observe(sample, settings);
        }
    }

    private static UpsSample Good(double second, UpsStatusFlags flags, double battery = 26.0)
    {
        UpsStatus status = new(0, 0, 220, 20, 0, battery, 29, flags, "raw");
        return new UpsSample(T0.AddSeconds(second), status, "raw", null, UpsStateTracker.FromFlags(flags), null);
    }

    private static UpsSample Failed(double second, UpsState state) =>
        new(T0.AddSeconds(second), null, null, "no answer", state, null);
}
