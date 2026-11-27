// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Protocol;

/// <summary>One parsed reply to the Megatec <c>Q1</c> status query.</summary>
/// <remarks>
/// A numeric field is null when the UPS left it blank or it could not be read.
/// Values are as reported: <see cref="BatteryVoltage"/> may be per cell or for the whole pack.
/// </remarks>
/// <param name="Raw">The reply exactly as received, kept for diagnostics.</param>
public sealed record UpsStatus(
    double? InputVoltage,
    double? InputFaultVoltage,
    double? OutputVoltage,
    int? LoadPercent,
    double? InputFrequency,
    double? BatteryVoltage,
    double? Temperature,
    UpsStatusFlags Flags,
    string Raw);
