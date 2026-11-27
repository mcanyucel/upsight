// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace UPSight.Core.Protocol;

/// <summary>Helpers shared by the Megatec reply parsers.</summary>
internal static class MegatecFields
{
    private static readonly char[] Padding = [' ', '\t', '\r', '\n', '\0'];

    /// <summary>Removes whitespace, line endings and stray null characters around a reply.</summary>
    public static string TrimPadding(string raw) => raw.Trim(Padding);

    /// <summary>Splits on spaces; runs of spaces count as one separator.</summary>
    public static string[] SplitFields(string body) => body.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // InvariantCulture: the UPS always uses '.' as the decimal separator, whatever the PC's locale.
    public static double? ParseDecimal(string field) =>
        double.TryParse(field, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out double value) ? value : null;

    public static int? ParseInteger(string field) =>
        int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;
}
