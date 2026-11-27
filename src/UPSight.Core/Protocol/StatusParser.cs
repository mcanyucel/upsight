// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;

namespace UPSight.Core.Protocol;

/// <summary>
/// Parses replies to the Megatec <c>Q1</c> status query, for example
/// <c>(222.0 000.0 222.0 015 50.0 27.5 29.0 00001000</c>.
/// </summary>
public static class StatusParser
{
    private const int FieldCount = 8;

    /// <summary>Parses a <c>Q1</c> reply.</summary>
    /// <returns>
    /// False if the reply is not a status reply at all (wrong prefix, wrong field count,
    /// unreadable status bits). Treat that as a communication error, not as data.
    /// </returns>
    public static bool TryParse(string? raw, [NotNullWhen(true)] out UpsStatus? status)
    {
        status = null;
        if (raw is null)
        {
            return false;
        }

        string text = MegatecFields.TrimPadding(raw);
        if (!text.StartsWith('('))
        {
            return false;
        }

        string[] fields = MegatecFields.SplitFields(text[1..]);
        if (fields.Length != FieldCount || !TryParseFlags(fields[7], out UpsStatusFlags flags))
        {
            return false;
        }

        status = new UpsStatus(
            InputVoltage: MegatecFields.ParseDecimal(fields[0]),
            InputFaultVoltage: MegatecFields.ParseDecimal(fields[1]),
            OutputVoltage: MegatecFields.ParseDecimal(fields[2]),
            LoadPercent: MegatecFields.ParseInteger(fields[3]),
            InputFrequency: MegatecFields.ParseDecimal(fields[4]),
            BatteryVoltage: MegatecFields.ParseDecimal(fields[5]),
            Temperature: MegatecFields.ParseDecimal(fields[6]),
            Flags: flags,
            Raw: raw);
        return true;
    }

    // "00001000" -> StandbyType. Read left to right, shifting each bit in from the right.
    private static bool TryParseFlags(string field, out UpsStatusFlags flags)
    {
        flags = UpsStatusFlags.None;
        if (field.Length != 8)
        {
            return false;
        }

        int bits = 0;
        foreach (char c in field)
        {
            if (c is not ('0' or '1'))
            {
                return false;
            }

            bits = (bits << 1) | (c - '0');
        }

        flags = (UpsStatusFlags)bits;
        return true;
    }
}
