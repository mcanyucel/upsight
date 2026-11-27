// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Abstractions;

/// <summary>
/// The complete list of things UPSight may ask a UPS. Every member is a read-only query.
/// </summary>
/// <remarks>
/// The numeric values mean nothing on purpose. Do not give members values such as
/// <c>Status = 3</c>: casting the enum to a number would then become a raw-index API.
/// See docs/SAFETY.md before adding a member.
/// </remarks>
public enum UpsQuery
{
    /// <summary>Megatec <c>Q1</c>: live status. Parse with <c>StatusParser</c>.</summary>
    Status,

    /// <summary>Megatec <c>I</c>: manufacturer, model, firmware. Parse with <c>InfoParser</c>.</summary>
    Info,

    /// <summary>Megatec <c>F</c>: rated values. Parse with <c>RatingParser</c>.</summary>
    Rating,
}
