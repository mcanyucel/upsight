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

    /// <summary>Another update server, given as <c>--update-server https://...</c>, for testing a release. Null for the usual one.</summary>
    public static Uri? UpdateServer(IEnumerable<string>? args)
    {
        string[] given = args?.ToArray() ?? [];
        int flag = Array.FindIndex(given, arg => string.Equals(arg, "--update-server", StringComparison.OrdinalIgnoreCase));
        return flag >= 0 && flag + 1 < given.Length
            && Uri.TryCreate(given[flag + 1], UriKind.Absolute, out Uri? server)
            && (server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp)
                ? server
                : null;
    }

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
