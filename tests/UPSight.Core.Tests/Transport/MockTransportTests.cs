// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;
using UPSight.Transport.Mock;

namespace UPSight.Core.Tests.Transport;

public sealed class MockTransportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Returns_the_scripted_reply()
    {
        await using var ups = new MockTransport().Reply(UpsQuery.Info, "#info\r");

        Assert.Equal("#info\r", await ups.QueryAsync(UpsQuery.Info, Ct));
    }

    [Fact]
    public async Task Uses_steps_in_order_and_then_repeats_the_last()
    {
        await using var ups = new MockTransport()
            .Reply(UpsQuery.Status, "first")
            .Reply(UpsQuery.Status, "second");

        Assert.Equal("first", await ups.QueryAsync(UpsQuery.Status, Ct));
        Assert.Equal("second", await ups.QueryAsync(UpsQuery.Status, Ct));
        Assert.Equal("second", await ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task Each_query_has_its_own_steps()
    {
        await using var ups = new MockTransport()
            .Reply(UpsQuery.Status, "status")
            .Reply(UpsQuery.Rating, "rating");

        Assert.Equal("rating", await ups.QueryAsync(UpsQuery.Rating, Ct));
        Assert.Equal("status", await ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task A_failure_step_throws_a_transport_exception_and_then_moves_on()
    {
        await using var ups = new MockTransport()
            .Fail(UpsQuery.Status, "unplugged")
            .Reply(UpsQuery.Status, "back");

        var ex = await Assert.ThrowsAsync<UpsTransportException>(() => ups.QueryAsync(UpsQuery.Status, Ct));
        Assert.Equal("unplugged", ex.Message);
        Assert.Equal("back", await ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task A_query_without_steps_is_a_test_mistake()
    {
        await using var ups = new MockTransport();

        await Assert.ThrowsAsync<InvalidOperationException>(() => ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task Rejects_an_undefined_query_like_the_real_transport()
    {
        await using var ups = MockTransport.ReferenceUnit();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ups.QueryAsync((UpsQuery)99, Ct));
        Assert.Throws<ArgumentOutOfRangeException>(() => ups.Reply((UpsQuery)99, "x"));
    }

    [Fact]
    public async Task Records_the_queries_it_received()
    {
        await using var ups = MockTransport.ReferenceUnit();

        await ups.QueryAsync(UpsQuery.Status, Ct);
        await ups.QueryAsync(UpsQuery.Rating, Ct);

        Assert.Equal([UpsQuery.Status, UpsQuery.Rating], ups.Received);
    }

    [Fact]
    public async Task Throws_after_dispose()
    {
        var ups = MockTransport.ReferenceUnit();
        await ups.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task Reference_unit_replies_parse()
    {
        await using var ups = MockTransport.ReferenceUnit();

        Assert.True(StatusParser.TryParse(await ups.QueryAsync(UpsQuery.Status, Ct), out _));
        Assert.True(InfoParser.TryParse(await ups.QueryAsync(UpsQuery.Info, Ct), out _));
        Assert.True(RatingParser.TryParse(await ups.QueryAsync(UpsQuery.Rating, Ct), out _));
    }
    [Fact]
    public async Task Plays_back_a_recording_in_order_then_repeats_the_last()
    {
        var device = new UpsDeviceInfo("recorded://ups", 0x0001, 0x0000, "MEC0003");
        await using MockTransport ups = MockTransport.FromRecording(new Recording
        {
            Device = device,
            Taken = DateTimeOffset.UnixEpoch,
            Readings =
            [
                new RecordedReading(TimeSpan.Zero, UpsQuery.Info, TimeSpan.Zero, "#info\r", null),
                new RecordedReading(TimeSpan.Zero, UpsQuery.Status, TimeSpan.Zero, "first", null),
                new RecordedReading(TimeSpan.Zero, UpsQuery.Status, TimeSpan.Zero, null, "timed out"),
                new RecordedReading(TimeSpan.Zero, UpsQuery.Status, TimeSpan.Zero, "last", null),
            ],
        });

        Assert.Same(device, ups.Device);
        Assert.Equal("#info\r", await ups.QueryAsync(UpsQuery.Info, Ct));
        Assert.Equal("first", await ups.QueryAsync(UpsQuery.Status, Ct));
        UpsTransportException ex = await Assert.ThrowsAsync<UpsTransportException>(() => ups.QueryAsync(UpsQuery.Status, Ct));
        Assert.Equal("timed out", ex.Message);
        Assert.Equal("last", await ups.QueryAsync(UpsQuery.Status, Ct));
        Assert.Equal("last", await ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task A_query_missing_from_the_recording_fails_like_a_silent_ups()
    {
        await using MockTransport ups = MockTransport.FromRecording(new Recording
        {
            Device = MockTransport.DefaultDevice,
            Taken = DateTimeOffset.UnixEpoch,
            Readings = [],
        });

        UpsTransportException ex = await Assert.ThrowsAsync<UpsTransportException>(() => ups.QueryAsync(UpsQuery.Rating, Ct));
        Assert.Equal("The recording has no Rating reply.", ex.Message);
    }
}
