// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using Bridgewiz.AppUpdate;

namespace UPSight.App;

/// <summary>What the About window and the update check say about this build.</summary>
internal static class AppInfo
{
    /// <summary>The product name; the update server also knows the app by this name.</summary>
    public const string Name = "UPSight";

    public const string Website = "https://github.com/mcanyucel/upsight";
    public const string Releases = Website + "/releases";
    public const string License = Website + "/blob/main/LICENSE";

    /// <summary>The update server (github.com/mcanyucel/app-update-server).</summary>
    private static readonly Uri UpdateServer = new("https://software.mustafacanyucel.com/");

    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    /// <summary>The version from Directory.Build.props, plus the git commit it was built from.</summary>
    public static string FullVersion { get; } =
        Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <param name="server">Another update server, for testing a release; null for the usual one.</param>
    public static UpdateOptions UpdateOptions(Uri? server) => new()
    {
        AppName = Name,
        CurrentVersion = Assembly.GetName().Version ?? new Version(0, 0, 0),
        Server = server ?? UpdateServer,
    };
}
