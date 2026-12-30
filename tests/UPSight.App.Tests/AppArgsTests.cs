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

    [Theory]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--hidden" }, true)]
    [InlineData(new[] { "--mock", "--HIDDEN" }, true)]
    public void Starts_hidden_when_started_with_windows(string[] args, bool expected)
    {
        Assert.Equal(expected, AppArgs.Hidden(args));
    }

    [Theory]
    [InlineData(new[] { "--mock", "--update-server", "http://localhost:5000/" }, "http://localhost:5000/")]
    [InlineData(new[] { "--update-server" }, null)]
    [InlineData(new[] { "--update-server", "--mock" }, null)]
    [InlineData(new[] { "--update-server", "file:///c:/x" }, null)]
    [InlineData(new string[0], null)]
    public void Takes_another_update_server(string[] args, string? expected)
    {
        Assert.Equal(expected, AppArgs.UpdateServer(args)?.ToString());
    }

    [Fact]
    public void No_arguments_mean_the_window_shows()
    {
        Assert.False(AppArgs.Hidden(null));
    }

    [Fact]
    public void No_arguments_mean_the_real_ups()
    {
        Assert.Equal(MockScenario.None, AppArgs.Mock(null));
    }
}
