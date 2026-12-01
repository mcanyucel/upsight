// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Protocol;

namespace UPSight.Core.Monitoring;

/// <summary>One status reading taken by <see cref="UpsMonitor"/>, good or failed.</summary>
/// <param name="At">When the query was sent (UTC).</param>
/// <param name="Status">The parsed reply, or null if the reading failed.</param>
/// <param name="Raw">The reply as received, or null if the UPS did not answer. Kept for diagnostics.</param>
/// <param name="Error">Why the reading failed, or null if it worked.</param>
/// <param name="State">The UPS state after this reading.</param>
/// <param name="Change">The state change this reading caused, or null.</param>
public sealed record UpsSample(
    DateTimeOffset At,
    UpsStatus? Status,
    string? Raw,
    string? Error,
    UpsState State,
    UpsStateChange? Change);
