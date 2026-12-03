// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;

namespace UPSight.Core.Tests.Monitoring;

public sealed class PollScheduleTests
{
    private static readonly TimeSpan Mains = TimeSpan.FromSeconds(10);

    [Fact]
    public void Reads_at_the_users_interval_while_all_is_well_on_mains()
    {
        Assert.Equal(Mains, PollSchedule.After(Sample(UpsState.OnMains), Mains));
    }

    [Theory]
    [InlineData(UpsState.Unknown)]
    [InlineData(UpsState.OnBattery)]
    [InlineData(UpsState.LowBattery)]
    [InlineData(UpsState.Fault)]
    [InlineData(UpsState.CommLost)]
    public void Reads_fast_off_mains(UpsState state)
    {
        Assert.Equal(TimeSpan.FromSeconds(2), PollSchedule.After(Sample(state), Mains));
    }

    [Fact]
    public void Reads_fast_after_a_failed_reading_on_mains()
    {
        // The first two failures keep the state (CommLost comes with the third).
        Assert.Equal(PollSchedule.Fast, PollSchedule.After(Sample(UpsState.OnMains, "timeout"), Mains));
    }

    [Fact]
    public void Is_never_slower_off_mains_than_on_mains()
    {
        TimeSpan faster = TimeSpan.FromSeconds(1);

        Assert.Equal(faster, PollSchedule.After(Sample(UpsState.OnBattery), faster));
    }

    private static UpsSample Sample(UpsState state, string? error = null) =>
        new(DateTimeOffset.UnixEpoch, null, null, error, state, null);
}
