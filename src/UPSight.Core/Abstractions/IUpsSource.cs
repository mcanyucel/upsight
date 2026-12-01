// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Abstractions;

/// <summary>Finds and opens a UPS: a real one, or a simulated one.</summary>
public interface IUpsSource
{
    /// <summary>True for a simulated UPS, so the UI can say so.</summary>
    bool IsSimulated { get; }

    /// <summary>
    /// Opens the first UPS found. A missing or unreachable UPS does not throw: the result says why.
    /// </summary>
    UpsOpenResult OpenFirst();
}

/// <summary>What <see cref="IUpsSource.OpenFirst"/> found.</summary>
/// <param name="Ups">The open UPS, or null if none could be opened. The caller disposes it.</param>
/// <param name="DevicesFound">How many matching devices were found, or null for a simulated UPS.</param>
/// <param name="Problem">Why no UPS was opened, or null if one was.</param>
public sealed record UpsOpenResult(IUpsTransport? Ups, int? DevicesFound, string? Problem);
