// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>
/// Simulated UPS units for <c>--mock</c> in the CLI and the app, and for tests: they show every
/// state without touching real hardware.
/// </summary>
/// <remarks>
/// The on-mains and on-battery replies are real ones from the reference unit
/// (tests/recordings/reference-unplug-2026-11-30.json; reading numbers in the comments). Low battery,
/// the first reply after mains returns, and AVR are made up in the same style: they have not been
/// captured yet.
/// </remarks>
public static class MockScenarios
{
    /// <summary>A short power cut: plays once, then stays on mains.</summary>
    public static MockTransport PowerCut()
    {
        MockTransport ups = MockTransport.ReferenceUnit(); // Info and Rating, and one reading on mains

        return ups
            .Reply(UpsQuery.Status, "(228.0 000.0 228.0 012 50.0 27.1 29.0 00001000\r") // 0
            .Reply(UpsQuery.Status, "(228.0 000.0 227.0 011 50.0 27.1 29.0 00001000\r") // 24

            // Mains fails: input and frequency drop to zero, output is a fixed 220.0, the load rises
            // and the battery falls.
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 26.3 29.0 10001000\r") // 27
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 015 00.0 25.8 29.0 10001000\r") // 31
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 025 00.0 25.1 29.0 10001000\r") // 38
            .Fail(UpsQuery.Status, "Simulated: the UPS did not answer the Status query within 3 s.")
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 023 00.0 24.8 29.0 10001000\r") // 42
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 027 00.0 25.0 29.0 10001000\r") // 71

            // Made up: the battery runs low.
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 027 00.0 22.4 29.0 11001000\r")
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 027 00.0 22.0 29.0 11001000\r")

            // Made up, as in reading 75: the flags already say mains is back, the input does not yet.
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 026 50.0 22.6 29.0 00001000\r")

            // Made up: mains came back low, so AVR boosts it while the battery recharges.
            .Reply(UpsQuery.Status, "(196.0 000.0 221.0 012 50.0 23.6 29.0 00101000\r")
            .Reply(UpsQuery.Status, "(197.0 000.0 221.0 012 50.0 24.3 29.0 00101000\r")

            // Normal again, charging. The last step repeats from here on.
            .Reply(UpsQuery.Status, "(227.0 000.0 227.0 011 49.8 25.7 29.0 00001000\r") // 78
            .Reply(UpsQuery.Status, "(228.0 000.0 228.0 011 50.0 25.8 29.0 00001000\r") // 82
            .Reply(UpsQuery.Status, "(229.0 000.0 228.0 011 50.2 26.6 29.0 00001000\r"); // 119
    }

    /// <summary>
    /// A long outage, for trying the shutdown rule (<c>--mock-outage</c> in the app): 20 s on mains,
    /// then on battery for good. The battery drains for 3 min, then stays low (b6) forever.
    /// </summary>
    /// <remarks>Made up in the style of the captured replies. Readings come every 2 s on battery.</remarks>
    public static MockTransport LongOutage()
    {
        MockTransport ups = MockTransport.ReferenceUnit()
            .Reply(UpsQuery.Status, "(228.0 000.0 228.0 012 50.0 27.1 29.0 00001000\r")
            .Reply(UpsQuery.Status, "(227.0 000.0 227.0 012 50.0 27.1 29.0 00001000\r");

        // 90 readings (3 min at 2 s) from 26.3 V down to 23.1 V, just above the low threshold.
        const int Steps = 90;
        for (int i = 0; i < Steps; i++)
        {
            double volts = 26.3 - (3.2 * i / (Steps - 1));
            ups.Reply(UpsQuery.Status, string.Create(
                CultureInfo.InvariantCulture, $"(000.0 000.0 220.0 020 00.0 {volts:00.0} 29.0 10001000\r"));
        }

        // The UPS says the battery is low; the last step repeats from here on.
        return ups.Reply(UpsQuery.Status, "(000.0 000.0 220.0 021 00.0 22.6 29.0 11001000\r");
    }
}
