// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App;

/// <summary>Which simulated UPS to run, if any.</summary>
public enum MockScenario
{
    /// <summary>The real UPS.</summary>
    None,

    /// <summary><c>--mock</c>: a short power cut.</summary>
    PowerCut,

    /// <summary><c>--mock-outage</c>: a long outage that drains the battery, for trying the shutdown rule.</summary>
    LongOutage,
}

/// <summary>The app's command line.</summary>
internal static class AppArgs
{
    /// <summary>Starts in the tray without showing the window; given by the start-with-Windows entry.</summary>
    public const string HiddenFlag = "--hidden";

    public static bool Hidden(IEnumerable<string>? args) =>
        args?.Contains(HiddenFlag, StringComparer.OrdinalIgnoreCase) ?? false;

    public static MockScenario Mock(IEnumerable<string>? args)
    {
        string[] given = args?.ToArray() ?? [];
        if (given.Contains("--mock-outage", StringComparer.OrdinalIgnoreCase))
        {
            return MockScenario.LongOutage;
        }

        return given.Contains("--mock", StringComparer.OrdinalIgnoreCase) ? MockScenario.PowerCut : MockScenario.None;
    }
}
