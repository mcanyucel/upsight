// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;

namespace UPSight.Core.Protocol;

/// <summary>
/// Parses replies to the Megatec <c>F</c> query: <c>#MMM.M QQQ SS.SS RR.R</c>
/// (rated voltage, rated current, nominal battery voltage, rated frequency).
/// </summary>
/// <remarks>
/// Blank fields arrive as a lone <c>.</c> (reference UPS: <c>#   .   .  24.00   . </c>),
/// so there are still four space-separated fields; each blank one becomes null.
/// </remarks>
public static class RatingParser
{
    private const int FieldCount = 4;

    /// <summary>Parses an <c>F</c> reply.</summary>
    /// <returns>False if the reply does not start with <c>#</c> or does not have four fields.</returns>
    public static bool TryParse(string? raw, [NotNullWhen(true)] out UpsRating? rating)
    {
        rating = null;
        if (raw is null)
        {
            return false;
        }

        string text = MegatecFields.TrimPadding(raw);
        if (!text.StartsWith('#'))
        {
            return false;
        }

        string[] fields = MegatecFields.SplitFields(text[1..]);
        if (fields.Length != FieldCount)
        {
            return false;
        }

        rating = new UpsRating(
            RatedVoltage: MegatecFields.ParseDecimal(fields[0]),
            RatedCurrent: MegatecFields.ParseDecimal(fields[1]),
            NominalBatteryVoltage: MegatecFields.ParseDecimal(fields[2]),
            RatedFrequency: MegatecFields.ParseDecimal(fields[3]),
            Raw: raw);
        return true;
    }
}
