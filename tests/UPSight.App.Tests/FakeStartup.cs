// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.App.Startup;

namespace UPSight.App.Tests;

/// <summary>Start with Windows in memory. Never touches the registry.</summary>
internal sealed class FakeStartup : IStartupRegistration
{
    public bool IsAvailable { get; init; } = true;

    public bool IsEnabled { get; set; }

    /// <summary>When set, <see cref="SetEnabled"/> fails with it.</summary>
    public string? Refusal { get; set; }

    public void SetEnabled(bool enabled)
    {
        if (Refusal is not null)
        {
            throw new UnauthorizedAccessException(Refusal);
        }

        IsEnabled = enabled;
    }
}
