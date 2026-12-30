// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Bridgewiz.AppUpdate;
using Bridgewiz.AppUpdate.Avalonia;
using UPSight.App.ViewModels;
using UPSight.App.Views;
using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Rules;

namespace UPSight.App.Updates;

/// <summary>
/// The About window and the updates: one quiet check per start if the user agreed to it, the offer,
/// and closing the app for the installer, which opens it again. Use it on the UI thread only.
/// </summary>
/// <remarks>
/// The dialogs need the main window. When the app starts in the tray, a toast announces the update
/// and the offer waits until the window is opened. Nothing that goes wrong here may stop the monitoring.
/// </remarks>
internal sealed class UpdateController
{
    // Development builds do not keep offering the released version; Check now still works.
#if DEBUG
    private static readonly bool ChecksByItself = false;
#else
    private static readonly bool ChecksByItself = true;
#endif

    private readonly Window _window;
    private readonly MainWindowViewModel _viewModel;
    private readonly SettingsStore _settings;
    private readonly INotifier _notifier;
    private readonly SingleInstance? _instance;
    private readonly Action _quit;
    private readonly UpdateClient _client;
    private AboutWindow? _about;
    private UpdateInfo? _found; // by the automatic check, not offered yet
    private bool _checked; // the automatic check got an answer, or is running
    private bool _busy; // a dialog of this class is open

    /// <param name="quit">Quits the app, saving the last readings.</param>
    /// <param name="server">Another update server, for testing a release; null for the usual one.</param>
    public UpdateController(
        Window window, MainWindowViewModel viewModel, SettingsStore settings, INotifier notifier, SingleInstance? instance, Action quit, Uri? server)
    {
        _window = window;
        _viewModel = viewModel;
        _settings = settings;
        _notifier = notifier;
        _instance = instance;
        _quit = quit;
        UpdateOptions options = AppInfo.UpdateOptions(server);
        _client = new UpdateClient(UpdateClient.CreateHttpClient(options), options);
        _window.Opened += (_, _) => Dispatcher.UIThread.Post(OnWindowOpened);
    }

    /// <summary>Call once when the app has started. With the window open, its Opened event does the rest.</summary>
    public void Start()
    {
        try
        {
            _client.CleanUp(); // the installers of earlier updates
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"UPSight: old installers not removed: {ex.Message}");
        }

        _ = CheckOnceAsync();
    }

    /// <summary>Opens About over the main window, which must be visible.</summary>
    public async void ShowAbout()
    {
        if (_about is { } open)
        {
            open.Activate();
        }
        else if (!_busy)
        {
            await GuardAsync(AboutAsync);
        }
    }

    // Also runs each time the window comes back from the tray.
    private async void OnWindowOpened()
    {
        if (_busy || !_window.IsVisible)
        {
            return;
        }

        if (_settings.Current.CheckForUpdates is null)
        {
            await GuardAsync(AboutAsync); // not asked yet
        }
        else if (_found is not null)
        {
            await GuardAsync(OfferFoundAsync);
        }
        else
        {
            await CheckOnceAsync(); // the check at the start failed, perhaps before the network was up
        }
    }

    private async Task AboutAsync()
    {
        var viewModel = new AboutViewModel(_settings, _client);
        _about = new AboutWindow { DataContext = viewModel, Icon = _window.Icon };
        AboutWindow window = _about;
        UpdateInfo? update;
        try
        {
            update = await window.ShowDialog<UpdateInfo?>(_window);
        }
        finally
        {
            _about = null;
        }

        if (!window.IsAnswered)
        {
            return;
        }

        if (viewModel.Save() is { } problem)
        {
            Trace.WriteLine($"UPSight: {problem}");
        }

        if (update is not null)
        {
            await OfferAsync(update);
        }
        else if (viewModel.IsFirstRun)
        {
            Dispatcher.UIThread.Post(() => _ = CheckOnceAsync());
        }
    }

    // The automatic check: at most one answered check per start.
    private async Task CheckOnceAsync()
    {
        if (!ChecksByItself || _checked || _settings.Current.CheckForUpdates != true)
        {
            return;
        }

        _checked = true;
        try
        {
            UpdateInfo? update = await _client.CheckAsync(TimeSpan.FromSeconds(15));
            if (update is null || UpdatePrompt.IsSkipped(update, _settings.Current.SkippedVersion))
            {
                return;
            }

            _found = update;
        }
        catch (Exception ex)
        {
            _checked = false; // again when the window is opened
            Trace.WriteLine($"UPSight: update check failed: {ex.Message}");
            return;
        }

        if (!_window.IsVisible)
        {
            Announce(_found);
        }
        else if (!_busy)
        {
            await GuardAsync(OfferFoundAsync);
        }
    }

    private void Announce(UpdateInfo update)
    {
        // Toasts replace each other, so it must not cover one about a power cut.
        if (!_viewModel.NotificationsPaused && _viewModel.State is UpsState.Unknown or UpsState.OnMains)
        {
            _notifier.Notify(new UpsNotification(
                $"UPSight {update.Version.ToString(3)} is available", "Open UPSight from its tray icon to install it."));
        }
    }

    private Task OfferFoundAsync()
    {
        UpdateInfo update = _found!;
        _found = null; // Later means: at the next start
        return OfferAsync(update);
    }

    private async Task OfferAsync(UpdateInfo update)
    {
        bool installing = false;
        try
        {
            installing = await new UpdatePrompt(_client, new StoredUpdateSettings(_settings)) { BeforeInstall = BeforeInstallAsync }
                .OfferAsync(_window, update);
        }
        finally
        {
            if (!installing)
            {
                _instance?.Hold();
            }
        }

        if (installing)
        {
            _quit();
        }
    }

    // The silent installer gives up when it finds the app's mutex, so let go of it first.
    private async Task<bool> BeforeInstallAsync()
    {
        if (UpdateGuard.Problem(_viewModel.State, _viewModel.Shutdown.IsCountingDown) is { } problem)
        {
            await new NoticeWindow("Update not installed", problem) { Icon = _window.Icon }.ShowDialog(_window);
            return false;
        }

        _instance?.Release();
        return true;
    }

    private async Task GuardAsync(Func<Task> dialogs)
    {
        _busy = true;
        try
        {
            await dialogs();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"UPSight: update failed: {ex}");
        }
        finally
        {
            _busy = false;
        }
    }
}
