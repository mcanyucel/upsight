// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Abstractions;

/// <summary>An open connection to one UPS.</summary>
/// <remarks>
/// Implementations run one query at a time and apply a timeout. There is deliberately no
/// method that takes a raw index or command string (see docs/SAFETY.md).
/// </remarks>
public interface IUpsTransport : IAsyncDisposable
{
    /// <summary>The device this transport is connected to.</summary>
    UpsDeviceInfo Device { get; }

    /// <summary>Sends a read-only query and returns the raw reply, unparsed.</summary>
    /// <exception cref="UpsTransportException">
    /// The UPS did not answer: unplugged, timed out, or the OS call failed.
    /// </exception>
    Task<string> QueryAsync(UpsQuery query, CancellationToken cancellationToken = default);
}
