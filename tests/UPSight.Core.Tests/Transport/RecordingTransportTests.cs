// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Core.Tests.Transport;

public sealed class RecordingTransportTests
{
    private const string OnMains = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";
    private const string Rating = "#   .   .  24.00   . \r";

    [Fact]
    public async Task Records_each_reply_with_when_it_was_sent_and_how_long_it_took()
    {
        // The clock moves 10 ms each time it is read: once at the start, then twice per query.
        await using var ups = new RecordingTransport(
            new MockTransport().Reply(UpsQuery.Status, OnMains).Reply(UpsQuery.Rating, Rating),
            new SteppingClock(stepMilliseconds: 10));

        Assert.Equal(OnMains, await ups.QueryAsync(UpsQuery.Status, TestContext.Current.CancellationToken));
        Assert.Equal(Rating, await ups.QueryAsync(UpsQuery.Rating, TestContext.Current.CancellationToken));

        Assert.Equal(
            [
                new RecordedReading(Ms(10), UpsQuery.Status, Ms(10), OnMains, null),
                new RecordedReading(Ms(30), UpsQuery.Rating, Ms(10), Rating, null),
            ],
            ups.Readings);
    }

    [Fact]
    public async Task Records_a_failure_and_still_throws_it()
    {
        await using var ups = new RecordingTransport(new MockTransport().Fail(UpsQuery.Status, "unplugged"));

        UpsTransportException ex = await Assert.ThrowsAsync<UpsTransportException>(
            () => ups.QueryAsync(UpsQuery.Status, TestContext.Current.CancellationToken));

        Assert.Equal("unplugged", ex.Message);
        RecordedReading reading = Assert.Single(ups.Readings);
        Assert.Equal(UpsQuery.Status, reading.Query);
        Assert.Null(reading.Reply);
        Assert.Equal("unplugged", reading.Error);
    }

    [Fact]
    public async Task Does_not_record_a_cancelled_query()
    {
        await using var ups = new RecordingTransport(MockTransport.ReferenceUnit());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ups.QueryAsync(UpsQuery.Status, cancelled.Token));

        Assert.Empty(ups.Readings);
    }

    [Fact]
    public async Task Reports_the_wrapped_device_and_disposes_it()
    {
        MockTransport inner = MockTransport.ReferenceUnit();
        var ups = new RecordingTransport(inner);

        Assert.Same(inner.Device, ups.Device);

        await ups.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => inner.QueryAsync(UpsQuery.Status, TestContext.Current.CancellationToken));
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    // A clock that moves forward a fixed step every time it is read, so timings are exact.
    private sealed class SteppingClock(long stepMilliseconds) : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => Interlocked.Add(ref _now, stepMilliseconds) - stepMilliseconds;
    }
}
