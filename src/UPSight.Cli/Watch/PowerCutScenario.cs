// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Cli.Watch;

/// <summary>
/// The simulated UPS behind <c>upsight watch --mock</c>: a short power cut that shows every
/// state, colour and note without touching real hardware.
/// </summary>
/// <remarks>
/// The on-battery replies are made up from the reference unit's format. They have not been
/// captured from real hardware yet (see the on-battery check in docs/ROADMAP.md).
/// </remarks>
internal static class PowerCutScenario
{
    /// <summary>Creates a mock UPS that plays the scenario once, then stays on mains.</summary>
    public static MockTransport Create()
    {
        MockTransport ups = MockTransport.ReferenceUnit(); // Info and Rating, and one reading on mains

        return ups
            .Reply(UpsQuery.Status, "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r")
            .Reply(UpsQuery.Status, "(226.0 000.0 226.0 012 50.0 27.1 29.0 00001000\r")

            // Mains fails: input drops to zero, the battery starts to fall.
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 25.9 29.0 10001000\r")
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 25.4 29.0 10001000\r")
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 24.8 29.0 10001000\r")
            .Fail(UpsQuery.Status, "Simulated: the UPS did not answer the Status query within 3 s.")
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 23.9 29.5 10001000\r")
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 23.1 29.5 10001000\r")

            // The battery runs low.
            .Reply(UpsQuery.Status, "(000.0 000.0 220.0 014 00.0 22.4 30.0 11001000\r")
            .Reply(UpsQuery.Status, "(000.0 000.0 219.0 014 00.0 22.0 30.0 11001000\r")

            // Mains comes back low, so AVR boosts it while the battery recharges.
            .Reply(UpsQuery.Status, "(196.0 000.0 221.0 012 50.0 23.6 30.0 00101000\r")
            .Reply(UpsQuery.Status, "(197.0 000.0 221.0 012 50.0 24.3 30.0 00101000\r")

            // Normal again. The last step repeats from here on.
            .Reply(UpsQuery.Status, "(225.0 000.0 225.0 012 50.0 25.2 29.5 00001000\r")
            .Reply(UpsQuery.Status, "(226.0 000.0 226.0 012 50.0 26.0 29.0 00001000\r")
            .Reply(UpsQuery.Status, "(227.0 000.0 227.0 012 49.9 26.6 29.0 00001000\r");
    }
}
