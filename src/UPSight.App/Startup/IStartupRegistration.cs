// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App.Startup;

/// <summary>Whether Windows starts this copy of UPSight when the user logs on.</summary>
public interface IStartupRegistration
{
    /// <summary>False with the simulated UPS: a test run must never register itself.</summary>
    bool IsAvailable { get; }

    /// <summary>True when Windows starts this copy (not another one, from an older folder say).</summary>
    bool IsEnabled { get; }

    /// <exception cref="InvalidOperationException">It is not available.</exception>
    /// <exception cref="IOException">The registry refused it.</exception>
    /// <exception cref="UnauthorizedAccessException">The registry refused it.</exception>
    /// <exception cref="System.Security.SecurityException">The registry refused it.</exception>
    void SetEnabled(bool enabled);
}
