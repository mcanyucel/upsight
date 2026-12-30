// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App.ViewModels;

/// <summary>The About window's links.</summary>
public static class AboutLinks
{
    public static Uri Website { get; } = new(AppInfo.Website);

    public static Uri Releases { get; } = new(AppInfo.Releases);

    public static Uri License { get; } = new(AppInfo.License);
}
