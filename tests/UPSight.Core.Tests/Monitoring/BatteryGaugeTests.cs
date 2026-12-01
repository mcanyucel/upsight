// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.Core.Tests.Monitoring;

public sealed class BatteryGaugeTests
{
    private const string OnMains = "00001000";
    private const string OnBattery = "10001000";
    private const string LowOnBattery = "11001000";

    // Voltages from the reference unplug capture where possible (24 V pack).
    [Theory]
    [InlineData(OnMains, 27.1, 24.0, BatteryLevel.Full)]     // idle, float charge
    [InlineData(OnMains, 25.4, 24.0, BatteryLevel.Ok)]       // just after mains came back: charging
    [InlineData(OnMains, 26.6, 24.0, BatteryLevel.Ok)]       // still charging 45 s later
    [InlineData(OnBattery, 26.3, 24.0, BatteryLevel.Full)]   // first reading on battery
    [InlineData(OnBattery, 25.8, 24.0, BatteryLevel.Full)]
    [InlineData(OnBattery, 25.0, 24.0, BatteryLevel.Ok)]     // after 48 s on battery
    [InlineData(OnBattery, 22.8, 24.0, BatteryLevel.Low)]    // made up: below 11.5 V per block
    [InlineData(LowOnBattery, 25.0, 24.0, BatteryLevel.Low)] // the UPS's own flag wins
    [InlineData(OnMains, 13.5, 12.0, BatteryLevel.Full)]     // a 12 V unit
    [InlineData(OnBattery, 2.2, null, BatteryLevel.Full)]    // a unit that reports per cell
    [InlineData(OnMains, 27.1, null, BatteryLevel.Unknown)]  // no nominal voltage to compare with
    public void Estimates_the_level(string flags, double volts, double? nominal, BatteryLevel expected) =>
        Assert.Equal(expected, BatteryGauge.Estimate(Status(flags, volts), nominal));

    [Fact]
    public void Is_unknown_without_a_battery_voltage() =>
        Assert.Equal(BatteryLevel.Unknown, BatteryGauge.Estimate(Status(OnMains, null), 24.0));

    private static UpsStatus Status(string flags, double? volts) =>
        new(230.0, 0.0, 230.0, 10, 50.0, volts, 29.0, (UpsStatusFlags)Convert.ToByte(flags, 2), "(test");
}
