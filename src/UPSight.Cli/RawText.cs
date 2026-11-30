// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace UPSight.Cli;

/// <summary>Helpers for showing raw UPS replies.</summary>
internal static class RawText
{
    /// <summary>
    /// Shows control characters as escapes, so "\r" or "\0" in a reply are visible instead of
    /// moving the cursor. Used for raw replies only.
    /// </summary>
    public static string Visible(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        var text = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            text.Append(c switch
            {
                '\r' => @"\r",
                '\n' => @"\n",
                '\t' => @"\t",
                '\0' => @"\0",
                _ when char.IsControl(c) => $@"\x{(int)c:X2}",
                _ => c.ToString(),
            });
        }

        return text.ToString();
    }
}
