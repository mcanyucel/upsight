// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Settings;

namespace UPSight.App.Tests;

/// <summary>Records what it was asked to turn off. Never touches the real machine.</summary>
internal sealed class FakeShutdownService : IShutdownService
{
    public List<ShutdownAction> Requests { get; } = [];

    public bool IsSimulated { get; init; }

    public bool CanHibernate => true;

    /// <summary>When set, <see cref="TurnOffAsync"/> fails with it.</summary>
    public string? Refusal { get; init; }

    /// <summary>What it reports having done; null for what was asked.</summary>
    public ShutdownAction? Outcome { get; init; }

    public Task<ShutdownAction> TurnOffAsync(ShutdownAction action)
    {
        Requests.Add(action);
        return Refusal is null
            ? Task.FromResult(Outcome ?? action)
            : Task.FromException<ShutdownAction>(new InvalidOperationException(Refusal));
    }
}
