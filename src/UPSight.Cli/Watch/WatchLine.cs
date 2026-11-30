// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Cli.Watch;

/// <summary>One output line of <c>upsight watch</c>.</summary>
/// <param name="Plain">The start of the line, written without colour. Empty for error lines.</param>
/// <param name="Highlighted">The rest of the line, written in the colour for <paramref name="Severity"/>.</param>
/// <param name="Severity">Picks the colour of <paramref name="Highlighted"/>.</param>
internal sealed record WatchLine(string Plain, string Highlighted, Severity Severity)
{
    /// <summary>The whole line as plain text, as written when colour is off.</summary>
    public override string ToString() => Plain + Highlighted;
}
