// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;

namespace UPSight.App.Updates;

/// <summary>
/// Decides whether an update may install now. Installing closes the app for a moment, and with it
/// the shutdown rule, so never while the UPS runs on battery.
/// </summary>
internal static class UpdateGuard
{
    /// <summary>Why the update has to wait, or null when it may install.</summary>
    /// <remarks>Without a UPS, or with one that does not answer, there is nothing to protect: updating is fine.</remarks>
    public static string? Problem(UpsState state, bool countingDown) =>
        countingDown || state is UpsState.OnBattery or UpsState.LowBattery
            ? "The UPS is running on battery, and installing an update would stop the monitoring for a moment. Try again when the power is back."
            : null;
}
