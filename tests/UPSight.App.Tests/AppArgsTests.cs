// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App.Tests;

public sealed class AppArgsTests
{
    [Theory]
    [InlineData(new string[0], MockScenario.None)]
    [InlineData(new[] { "--mock" }, MockScenario.PowerCut)]
    [InlineData(new[] { "--MOCK" }, MockScenario.PowerCut)]
    [InlineData(new[] { "--mock-outage" }, MockScenario.LongOutage)]
    [InlineData(new[] { "--mock", "--mock-outage" }, MockScenario.LongOutage)]
    [InlineData(new[] { "--other" }, MockScenario.None)]
    public void Picks_the_simulated_ups(string[] args, MockScenario expected)
    {
        Assert.Equal(expected, AppArgs.Mock(args));
    }

    [Fact]
    public void No_arguments_mean_the_real_ups()
    {
        Assert.Equal(MockScenario.None, AppArgs.Mock(null));
    }
}
