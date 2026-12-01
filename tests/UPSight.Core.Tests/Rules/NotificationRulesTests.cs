// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;
using UPSight.Core.Rules;

namespace UPSight.Core.Tests.Rules;

public sealed class NotificationRulesTests
{
    [Theory]
    [InlineData(UpsState.OnMains, UpsState.OnBattery, "Power cut")]
    [InlineData(UpsState.Unknown, UpsState.OnBattery, "Power cut")]   // started during a power cut
    [InlineData(UpsState.CommLost, UpsState.OnBattery, "Power cut")]
    [InlineData(UpsState.OnBattery, UpsState.LowBattery, "Battery low")]
    [InlineData(UpsState.OnBattery, UpsState.OnMains, "Power restored")]
    [InlineData(UpsState.LowBattery, UpsState.OnMains, "Power restored")]
    [InlineData(UpsState.OnMains, UpsState.Fault, "UPS fault")]
    [InlineData(UpsState.Fault, UpsState.OnMains, "UPS fault cleared")]
    [InlineData(UpsState.OnMains, UpsState.CommLost, "UPS not answering")]
    [InlineData(UpsState.Unknown, UpsState.CommLost, "UPS not answering")]
    [InlineData(UpsState.CommLost, UpsState.OnMains, "UPS answering again")]
    public void Notifies(UpsState from, UpsState to, string title) =>
        Assert.Equal(title, NotificationRules.For(new UpsStateChange(from, to))?.Title);

    [Theory]
    [InlineData(UpsState.Unknown, UpsState.OnMains)]       // the app has just started
    [InlineData(UpsState.LowBattery, UpsState.OnBattery)]  // a flickering low battery flag
    public void Stays_quiet(UpsState from, UpsState to) =>
        Assert.Null(NotificationRules.For(new UpsStateChange(from, to)));

    [Fact]
    public void Every_notification_has_a_body()
    {
        foreach (UpsState from in Enum.GetValues<UpsState>())
        {
            foreach (UpsState to in Enum.GetValues<UpsState>().Where(to => to != from))
            {
                if (NotificationRules.For(new UpsStateChange(from, to)) is { } notification)
                {
                    Assert.False(string.IsNullOrWhiteSpace(notification.Body), $"{from} -> {to}");
                }
            }
        }
    }
}
