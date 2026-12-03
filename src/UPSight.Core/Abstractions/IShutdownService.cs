// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Settings;

namespace UPSight.Core.Abstractions;

/// <summary>Turns the computer off: shut down or hibernate. Never the UPS (docs/SAFETY.md).</summary>
public interface IShutdownService
{
    /// <summary>True when nothing is really turned off (the simulated UPS).</summary>
    bool IsSimulated { get; }

    /// <summary>True when the computer can hibernate (hibernation enabled in Windows).</summary>
    bool CanHibernate { get; }

    /// <summary>
    /// Starts turning the computer off and returns once the system has accepted it. Running apps
    /// are closed without asking (a "Save changes?" dialog would block the shutdown until the
    /// battery dies). If hibernating fails, it shuts down instead.
    /// </summary>
    /// <returns>What it did: <paramref name="action"/>, or <see cref="ShutdownAction.Shutdown"/> after a failed hibernate.</returns>
    /// <exception cref="InvalidOperationException">The system refused; the message says why.</exception>
    Task<ShutdownAction> TurnOffAsync(ShutdownAction action);
}
