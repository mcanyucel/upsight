// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App;

/// <summary>Where the app keeps its files.</summary>
internal static class AppPaths
{
    /// <summary>
    /// <c>%LOCALAPPDATA%\UPSight</c>: the history database and the toast icon. Created if missing.
    /// </summary>
    /// <exception cref="IOException">The folder cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be created.</exception>
    public static string LocalData()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UPSight");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// <c>%APPDATA%\UPSight</c>: the settings, which roam with the user's profile. Not created here.
    /// </summary>
    public static string RoamingData() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UPSight");
}
