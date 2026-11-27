// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;

namespace UPSight.Core.Protocol;

/// <summary>
/// Parses replies to the Megatec <c>I</c> query: <c>#Company_Name UPS_Model Version</c>
/// in fixed-width columns of 15, 10 and 10 characters, separated by one space.
/// </summary>
/// <remarks>
/// The columns are read by position, not split on spaces, because a company or model
/// name can contain spaces ("ACME POWER").
/// </remarks>
public static class InfoParser
{
    private const int ManufacturerStart = 0, ManufacturerLength = 15;
    private const int ModelStart = 16, ModelLength = 10;
    private const int VersionStart = 27, VersionLength = 10;

    /// <summary>Parses an <c>I</c> reply.</summary>
    /// <returns>False if the reply does not start with <c>#</c>.</returns>
    public static bool TryParse(string? raw, [NotNullWhen(true)] out UpsInfo? info)
    {
        info = null;
        if (raw is null)
        {
            return false;
        }

        string text = MegatecFields.TrimPadding(raw);
        if (!text.StartsWith('#'))
        {
            return false;
        }

        string body = text[1..];
        info = new UpsInfo(
            Manufacturer: Column(body, ManufacturerStart, ManufacturerLength),
            Model: Column(body, ModelStart, ModelLength),
            FirmwareVersion: Column(body, VersionStart, VersionLength),
            Raw: raw);
        return true;
    }

    // One fixed-width column, trimmed; null if blank. A reply cut short (for example with its
    // trailing spaces removed) simply yields shorter or missing columns.
    private static string? Column(string body, int start, int length)
    {
        if (start >= body.Length)
        {
            return null;
        }

        string value = body.Substring(start, Math.Min(length, body.Length - start)).Trim();
        return value.Length == 0 ? null : value;
    }
}
