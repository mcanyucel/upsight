// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Transport.Mock;

namespace UPSight.Core.Tests.Monitoring;

public sealed class UpsStateTrackerTests
{
    private const string OnMains = "00001000";
    private const string OnBattery = "10001000";

    // Flags written as in a Q1 reply, b7 first.
    [Theory]
    [InlineData("00001000", UpsState.OnMains)]    // normal
    [InlineData("10001000", UpsState.OnBattery)]  // mains lost
    [InlineData("11001000", UpsState.LowBattery)] // mains lost, battery low
    [InlineData("01001000", UpsState.OnMains)]    // recharging after an outage
    [InlineData("00101000", UpsState.OnMains)]    // AVR
    [InlineData("10001100", UpsState.OnMains)]    // self-test: a standby UPS runs on battery
    [InlineData("00011000", UpsState.Fault)]      // UPS failed
    [InlineData("10001010", UpsState.Fault)]      // shutdown active
    public void Maps_flags_to_a_state(string flags, UpsState expected) =>
        Assert.Equal(expected, UpsStateTracker.FromFlags(Flags(flags)));

    [Fact]
    public void Starts_unknown_and_reports_the_first_reading_as_a_change()
    {
        var tracker = new UpsStateTracker();
        Assert.Equal(UpsState.Unknown, tracker.State);

        Assert.Equal(new UpsStateChange(UpsState.Unknown, UpsState.OnMains), tracker.Observe(Status(OnMains)));
        Assert.Null(tracker.Observe(Status(OnMains)));
        Assert.Equal(UpsState.OnMains, tracker.State);
    }

    [Fact]
    public void Reports_comm_lost_only_after_three_failures_in_a_row()
    {
        var tracker = new UpsStateTracker();
        tracker.Observe(Status(OnBattery));

        Assert.Null(tracker.ObserveFailure());
        Assert.Null(tracker.ObserveFailure());
        Assert.Equal(UpsState.OnBattery, tracker.State);

        Assert.Equal(new UpsStateChange(UpsState.OnBattery, UpsState.CommLost), tracker.ObserveFailure());
        Assert.Null(tracker.ObserveFailure());

        Assert.Equal(new UpsStateChange(UpsState.CommLost, UpsState.OnBattery), tracker.Observe(Status(OnBattery)));
    }

    [Fact]
    public void A_good_reading_resets_the_failure_count()
    {
        var tracker = new UpsStateTracker();
        tracker.Observe(Status(OnMains));

        tracker.ObserveFailure();
        tracker.ObserveFailure();
        tracker.Observe(Status(OnMains));
        tracker.ObserveFailure();
        tracker.ObserveFailure();

        Assert.Equal(UpsState.OnMains, tracker.State);
    }

    [Fact]
    public void Goes_from_unknown_to_comm_lost_if_the_ups_never_answers()
    {
        var tracker = new UpsStateTracker(failuresBeforeCommLost: 1);

        Assert.Equal(new UpsStateChange(UpsState.Unknown, UpsState.CommLost), tracker.ObserveFailure());
    }

    [Fact]
    public void Rejects_fewer_than_one_failure_before_comm_lost() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new UpsStateTracker(failuresBeforeCommLost: 0));

    [Fact]
    public void Follows_the_reference_unplug_capture()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "recordings", "reference-unplug-2026-11-30.json");
        Recording recording = RecordingJson.Read(File.ReadAllText(path));

        var tracker = new UpsStateTracker();
        List<(int Reading, UpsStateChange Change)> changes = [];
        int index = 0;
        foreach (RecordedReading reading in recording.Readings.Where(reading => reading.Query == UpsQuery.Status))
        {
            Assert.True(StatusParser.TryParse(reading.Reply, out UpsStatus? status));
            if (tracker.Observe(status) is { } change)
            {
                changes.Add((index, change));
            }

            index++;
        }

        // Mains pulled before reading 27 and back at reading 75, where the input still reads 000.0.
        Assert.Equal(
        [
            (0, new UpsStateChange(UpsState.Unknown, UpsState.OnMains)),
            (27, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)),
            (75, new UpsStateChange(UpsState.OnBattery, UpsState.OnMains)),
        ],
        changes);
    }

    private static UpsStatusFlags Flags(string bits) => (UpsStatusFlags)Convert.ToByte(bits, 2);

    private static UpsStatus Status(string bits) =>
        new(230.0, 0.0, 230.0, 10, 50.0, 27.0, 29.0, Flags(bits), $"(test {bits}");
}
