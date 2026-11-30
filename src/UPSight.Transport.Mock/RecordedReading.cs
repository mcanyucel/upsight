// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>One query sent to a UPS, and what came back. Exactly one of the last two is set.</summary>
/// <param name="At">When the query was sent, counted from the start of the recording.</param>
/// <param name="Query">What was asked.</param>
/// <param name="Took">How long the UPS took to answer, or to fail.</param>
/// <param name="Reply">The raw reply, unparsed, or null if the query failed.</param>
/// <param name="Error">Why the query failed, or null if it was answered.</param>
public sealed record RecordedReading(TimeSpan At, UpsQuery Query, TimeSpan Took, string? Reply, string? Error);
