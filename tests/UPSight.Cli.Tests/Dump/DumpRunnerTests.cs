// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Cli.Dump;
using UPSight.Cli.Watch;
using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Cli.Tests.Dump;

public sealed class DumpRunnerTests
{
    private const string OnMains = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";

    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(1);

    [Fact]
    public async Task Reads_info_and_rating_once_then_the_status_as_often_as_asked()
    {
        await using var ups = new RecordingTransport(MockTransport.ReferenceUnit());

        bool complete = await DumpRunner.RunAsync(ups, count: 3, Fast, TestContext.Current.CancellationToken);

        Assert.True(complete);
        Assert.Equal(
            [UpsQuery.Info, UpsQuery.Rating, UpsQuery.Status, UpsQuery.Status, UpsQuery.Status],
            ups.Readings.Select(reading => reading.Query));
        Assert.All(ups.Readings, reading => Assert.NotNull(reading.Reply));
    }

    [Fact]
    public async Task Keeps_going_when_the_ups_does_not_answer()
    {
        await using var ups = new RecordingTransport(new MockTransport()
            .Fail(UpsQuery.Info, "no info")
            .Fail(UpsQuery.Rating, "no rating")
            .Fail(UpsQuery.Status, "no status")
            .Reply(UpsQuery.Status, OnMains));

        bool complete = await DumpRunner.RunAsync(ups, count: 2, Fast, TestContext.Current.CancellationToken);

        Assert.True(complete);
        Assert.Equal(["no info", "no rating", "no status", null], ups.Readings.Select(reading => reading.Error));
        Assert.Equal(OnMains, ups.Readings[3].Reply);
    }

    [Fact]
    public async Task Records_the_error_in_the_simulated_power_cut()
    {
        await using var ups = new RecordingTransport(PowerCutScenario.Create());

        await DumpRunner.RunAsync(ups, count: 10, Fast, TestContext.Current.CancellationToken);

        // Info, Rating, then the 7th status reading is the simulated failure.
        Assert.Equal(12, ups.Readings.Count);
        Assert.Equal([8], ups.Readings.Index().Where(item => item.Item.Error is not null).Select(item => item.Index));
    }

    [Fact]
    public async Task Stops_when_cancelled_and_keeps_what_it_read()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var ups = new RecordingTransport(new CancelAfterStatus(MockTransport.ReferenceUnit(), stop));

        // An hour between readings: only cancelling can end this quickly.
        bool complete = await DumpRunner.RunAsync(ups, count: 5, TimeSpan.FromHours(1), stop.Token);

        Assert.False(complete);
        Assert.Equal([UpsQuery.Info, UpsQuery.Rating, UpsQuery.Status], ups.Readings.Select(reading => reading.Query));
    }

    // Presses "Ctrl+C" right after the first status reply comes back.
    private sealed class CancelAfterStatus(IUpsTransport inner, CancellationTokenSource stop) : IUpsTransport
    {
        public UpsDeviceInfo Device => inner.Device;

        public async Task<string> QueryAsync(UpsQuery query, CancellationToken cancellationToken = default)
        {
            string reply = await inner.QueryAsync(query, cancellationToken);
            if (query == UpsQuery.Status)
            {
                await stop.CancelAsync();
            }

            return reply;
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
