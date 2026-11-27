// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Core.Protocol;

/// <summary>
/// The allow-list: which USB string descriptor index runs which query on the generic
/// <c>0001:0000</c> chip (NUT's "krauler" method). Reading an index runs a command, so
/// this is the only place in UPSight where an index appears.
/// </summary>
/// <remarks>
/// Only 3, 12 and 13 are verified safe on real hardware. Other indices start battery tests
/// or toggle the beeper. Do not add one without reading docs/SAFETY.md.
/// </remarks>
public static class StringDescriptorIndex
{
    /// <summary>Returns the descriptor index for a query.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="query"/> is not a defined <see cref="UpsQuery"/>, for example <c>(UpsQuery)4</c>.
    /// </exception>
    public static byte For(UpsQuery query) => query switch
    {
        UpsQuery.Status => 3,   // Q1
        UpsQuery.Info => 12,    // I
        UpsQuery.Rating => 13,  // F
        _ => throw new ArgumentOutOfRangeException(nameof(query), query, "Not a known UPS query."),
    };
}
