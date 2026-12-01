// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Cli.Watch;

/// <summary>
/// The simulated UPS behind <c>upsight watch --mock</c>: a short power cut that shows every
/// state, colour and note without touching real hardware.
/// </summary>
/// <remarks>
/// The on-mains and on-battery replies are real ones from the reference unit
/// (tests/recordings/reference-unplug-2026-11-30.json; reading numbers in the comments). Low battery,
/// the first reply after mains returns, and AVR are made up in the same style: they have not been
/// captured yet.
/// </remarks>
internal static class PowerCutScenario
{
    /// <summary>Creates a mock UPS that plays the scenario once, then stays on mains.</summary>
    public static MockTransport Create()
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
}
