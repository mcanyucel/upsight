// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Core.Tests.Transport;

public sealed class MockUpsSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Opens_the_power_cut_scenario_and_says_it_is_simulated()
    {
        var source = new MockUpsSource();

        UpsOpenResult opened = source.OpenFirst();
        await using IUpsTransport ups = Assert.IsType<MockTransport>(opened.Ups);

        Assert.True(source.IsSimulated);
        Assert.Null(opened.DevicesFound);
        Assert.Null(opened.Problem);
        Assert.Equal(MockTransport.DefaultDevice, ups.Device);
        Assert.Equal("(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r", await ups.QueryAsync(UpsQuery.Status, Ct));
    }

    [Fact]
    public async Task Each_open_starts_the_scenario_from_the_beginning()
    {
        var source = new MockUpsSource();
        await using IUpsTransport first = source.OpenFirst().Ups!;
        await using IUpsTransport second = source.OpenFirst().Ups!;

        string reply = await first.QueryAsync(UpsQuery.Status, Ct);
        await first.QueryAsync(UpsQuery.Status, Ct);

        Assert.Equal(reply, await second.QueryAsync(UpsQuery.Status, Ct));
    }
}
