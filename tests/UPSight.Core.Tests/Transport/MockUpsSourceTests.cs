// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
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

    [Fact]
    public async Task The_long_outage_drains_the_battery_and_then_stays_low()
    {
        await using IUpsTransport ups = new MockUpsSource(MockScenarios.LongOutage).OpenFirst().Ups!;
        UpsStateTracker tracker = new();
        List<UpsState> states = [];
        List<double> batteries = [];

        for (int i = 0; i < 100; i++)
        {
            Assert.True(StatusParser.TryParse(await ups.QueryAsync(UpsQuery.Status, Ct), out UpsStatus? status));
            tracker.Observe(status);
            states.Add(tracker.State);
            batteries.Add(status.BatteryVoltage!.Value);
        }

        Assert.Equal([UpsState.OnMains, UpsState.OnMains, UpsState.OnMains], states.Take(3));
        Assert.All(states.Skip(3).Take(90), state => Assert.Equal(UpsState.OnBattery, state));
        Assert.All(states.Skip(93), state => Assert.Equal(UpsState.LowBattery, state));
        Assert.Equal(26.3, batteries[3]);
        Assert.Equal(23.1, batteries[92]);
        Assert.True(batteries.Skip(3).Take(90).Zip(batteries.Skip(4).Take(89)).All(pair => pair.First >= pair.Second));
    }
}
