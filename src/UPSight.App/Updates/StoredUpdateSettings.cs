// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Bridgewiz.AppUpdate.Avalonia;

namespace UPSight.App.Updates;

/// <summary>The update choices the update dialog reads and changes, kept in the app's settings.</summary>
internal sealed class StoredUpdateSettings(SettingsStore store) : IUpdateSettings
{
    private string? _skipped = store.Current.SkippedVersion;

    public bool CheckOnStartup => store.Current.CheckForUpdates == true;

    public string? SkippedVersion
    {
        get => _skipped;
        set => _skipped = value;
    }

    public void Save()
    {
        try
        {
            store.Save(store.Current with { SkippedVersion = _skipped });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The version is offered again at the next start; no reason to stop the app.
            Trace.WriteLine($"UPSight: the skipped version was not saved: {ex.Message}");
        }
    }
}
