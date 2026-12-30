// SPDX-License-Identifier: GPL-3.0-or-later

using Bridgewiz.AppUpdate;
using CommunityToolkit.Mvvm.ComponentModel;

namespace UPSight.App.ViewModels;

/// <summary>
/// About: the version, a manual update check and the "check automatically" setting. It opens by
/// itself the first time, to ask about that setting: nothing is checked or saved until it is closed.
/// </summary>
public sealed partial class AboutViewModel : ObservableObject
{
    private readonly SettingsStore _settings;
    private readonly UpdateClient _client;

    public AboutViewModel(SettingsStore settings, UpdateClient client)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(client);
        _settings = settings;
        _client = client;
        IsFirstRun = settings.Current.CheckForUpdates is null;
        CheckAutomatically = settings.Current.CheckForUpdates ?? true;
    }

    /// <summary>True until the user has once closed this window: they have not been asked yet.</summary>
    public bool IsFirstRun { get; }

    public string Heading => IsFirstRun ? "Welcome to UPSight" : "UPSight";

    public string CloseText => IsFirstRun ? "Continue" : "Close";

    public string VersionText { get; } = $"Version {AppInfo.FullVersion.Split('+')[0]}";

    /// <summary>With the git commit, for bug reports.</summary>
    public string FullVersion => AppInfo.FullVersion;

    /// <summary>What a check sends, and where.</summary>
    public string Privacy =>
        "Looks for a new version when UPSight starts, and asks before installing it. A check sends your UPSight "
        + $"version and processor type to {_client.Options.Server.Host}, nothing about you or your UPS.";

    [ObservableProperty]
    public partial bool CheckAutomatically { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCheck))]
    public partial bool IsChecking { get; private set; }

    public bool CanCheck => !IsChecking;

    /// <summary>What the last check found, or that one is running.</summary>
    [ObservableProperty]
    public partial string? Status { get; private set; }

    /// <summary>Why the last check failed.</summary>
    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>Looks for a newer version now. Null when there is none or the check failed.</summary>
    public async Task<UpdateInfo?> CheckNowAsync(CancellationToken cancellationToken = default)
    {
        if (IsChecking)
        {
            return null;
        }

        IsChecking = true;
        Error = null;
        Status = "Checking...";
        try
        {
            UpdateInfo? update = await _client.CheckAsync(TimeSpan.FromSeconds(15), cancellationToken);
            Status = update is null ? "You have the latest version." : $"Version {update.Version.ToString(3)} is available.";
            return update;
        }
        catch (UpdateException ex)
        {
            Status = null;
            Error = ex.Message;
            return null;
        }
        catch (OperationCanceledException)
        {
            Status = null; // the window was closed
            return null;
        }
        finally
        {
            IsChecking = false;
        }
    }

    /// <summary>Saves the choice, if it is new.</summary>
    /// <returns>Why it was not saved, or null.</returns>
    public string? Save()
    {
        if (_settings.Current.CheckForUpdates == CheckAutomatically)
        {
            return null;
        }

        try
        {
            _settings.Save(_settings.Current with { CheckForUpdates = CheckAutomatically });
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Settings not saved: {ex.Message}";
        }
    }
}
