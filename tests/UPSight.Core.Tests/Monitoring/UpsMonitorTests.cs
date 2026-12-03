// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Transport.Mock;

namespace UPSight.Core.Tests.Monitoring;

public sealed class UpsMonitorTests
{
    private const string OnMains = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";
    private const string OnBattery = "(000.0 000.0 220.0 014 00.0 26.3 29.0 10001000\r";

    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reports_the_state_and_its_changes_for_each_reading()
    {
        await using var ups = new MockTransport()
            .Reply(UpsQuery.Status, OnMains)
            .Reply(UpsQuery.Status, OnBattery)
            .Fail(UpsQuery.Status, "one")
            .Fail(UpsQuery.Status, "two")
            .Fail(UpsQuery.Status, "three")
            .Reply(UpsQuery.Status, OnBattery);
        var monitor = new UpsMonitor(ups, Fast);

        List<UpsSample> samples = await monitor.ReadAllAsync(Ct).Take(6).ToListAsync(Ct);

        Assert.Equal(
            [UpsState.OnMains, UpsState.OnBattery, UpsState.OnBattery, UpsState.OnBattery, UpsState.CommLost, UpsState.OnBattery],
            samples.Select(sample => sample.State));
        Assert.Equal(
        [
            new UpsStateChange(UpsState.Unknown, UpsState.OnMains),
            new UpsStateChange(UpsState.OnMains, UpsState.OnBattery),
            null,
            null,
            new UpsStateChange(UpsState.OnBattery, UpsState.CommLost),
            new UpsStateChange(UpsState.CommLost, UpsState.OnBattery),
        ],
        samples.Select(sample => sample.Change));
        Assert.Equal([null, null, "one", "two", "three", null], samples.Select(sample => sample.Error));
        Assert.Equal(UpsState.OnBattery, monitor.State);
    }

    [Fact]
    public async Task Keeps_the_raw_text_of_a_reply_that_does_not_parse()
    {
        await using var ups = new MockTransport().Reply(UpsQuery.Status, "#garbage\r");
        var monitor = new UpsMonitor(ups, Fast);

        UpsSample sample = await monitor.ReadAllAsync(Ct).FirstAsync(Ct);

        Assert.Null(sample.Status);
        Assert.Equal("#garbage\r", sample.Raw);
        Assert.Equal("not a valid status reply", sample.Error);
    }

    [Fact]
    public async Task Sends_only_the_status_query()
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();
        var monitor = new UpsMonitor(ups, Fast);

        await monitor.ReadAllAsync(Ct).Take(3).ToListAsync(Ct);

        Assert.Equal([UpsQuery.Status, UpsQuery.Status, UpsQuery.Status], ups.Received);
    }

    [Fact]
    public async Task Takes_the_timestamp_from_the_given_clock()
    {
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        await using MockTransport ups = MockTransport.ReferenceUnit();
        var monitor = new UpsMonitor(ups, Fast, new FixedClock(now));

        UpsSample sample = await monitor.ReadAllAsync(Ct).FirstAsync(Ct);

        Assert.Equal(now, sample.At);
    }

    [Fact]
    public async Task Throws_when_cancelled_before_the_first_reading()
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();
        var monitor = new UpsMonitor(ups, Fast);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await monitor.ReadAllAsync(cancelled.Token).ToListAsync(Ct));
        Assert.Empty(ups.Received);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Rejects_an_interval_that_is_not_positive(int milliseconds)
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();

        Assert.Throws<ArgumentOutOfRangeException>(() => new UpsMonitor(ups, TimeSpan.FromMilliseconds(milliseconds)));
    }

    [Fact]
    public async Task Follows_the_reference_unplug_capture()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "recordings", "reference-unplug-2026-11-30.json");
        await using MockTransport ups = MockTransport.FromRecording(RecordingJson.Read(File.ReadAllText(path)));
        var monitor = new UpsMonitor(ups, Fast);

        List<UpsSample> samples = await monitor.ReadAllAsync(Ct).Take(120).ToListAsync(Ct);

        Assert.All(samples, sample => Assert.Null(sample.Error));
        Assert.Equal(
            [0, 27, 75],
            samples.Index().Where(item => item.Item.Change is not null).Select(item => item.Index));
        Assert.Equal(UpsState.OnMains, monitor.State);
    }

    [Fact]
    public async Task Waits_the_interval_chosen_after_each_reading()
    {
        await using var ups = new MockTransport()
            .Reply(UpsQuery.Status, OnMains)
            .Reply(UpsQuery.Status, OnBattery)
            .Reply(UpsQuery.Status, OnBattery);
        var clock = new WaitRecordingClock();
        List<UpsState> asked = [];
        var monitor = new UpsMonitor(
            ups,
            sample =>
            {
                asked.Add(sample.State);
                return sample.State == UpsState.OnMains ? TimeSpan.FromMilliseconds(300) : TimeSpan.FromMilliseconds(100);
            },
            clock);

        await monitor.ReadAllAsync(Ct).Take(3).ToListAsync(Ct);

        Assert.Equal([UpsState.OnMains, UpsState.OnBattery], asked); // not after the last one taken
        Assert.Equal(2, clock.Waits.Count);
        Assert.InRange(clock.Waits[0], TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(300)); // less the reading's own time
        Assert.InRange(clock.Waits[1], TimeSpan.Zero, TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public async Task Reads_at_once_when_the_interval_has_already_passed()
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();
        var clock = new WaitRecordingClock();
        var monitor = new UpsMonitor(ups, _ => TimeSpan.Zero, clock);

        await monitor.ReadAllAsync(Ct).Take(3).ToListAsync(Ct);

        Assert.Empty(clock.Waits);
    }

    // Records the waits (Task.Delay makes a one-shot timer), but runs them at once.
    private sealed class WaitRecordingClock : TimeProvider
    {
        public List<TimeSpan> Waits { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (Waits)
            {
                Waits.Add(dueTime);
            }

            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    // A clock that always says the same time. Timers still run on the real clock.
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
