// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Protocol;

/// <summary>One parsed reply to the Megatec <c>I</c> (information) query.</summary>
/// <remarks>
/// Many units leave these fields blank (null here). Never use them to identify the UPS.
/// </remarks>
/// <param name="Raw">The reply exactly as received, kept for diagnostics.</param>
public sealed record UpsInfo(
    string? Manufacturer,
    string? Model,
    string? FirmwareVersion,
    string Raw);
