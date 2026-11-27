// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Protocol;

/// <summary>One parsed reply to the Megatec <c>F</c> (rating) query.</summary>
/// <remarks>
/// Many units fill in only some fields (null here). The VA / W rating is not part of this
/// reply, so the user enters it in the settings.
/// </remarks>
/// <param name="Raw">The reply exactly as received, kept for diagnostics.</param>
public sealed record UpsRating(
    double? RatedVoltage,
    double? RatedCurrent,
    double? NominalBatteryVoltage,
    double? RatedFrequency,
    string Raw);
