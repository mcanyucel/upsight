// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using UPSight.App.Shutdown;
using UPSight.App.Tray;
using UPSight.App.Updates;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;

namespace UPSight.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private CancellationTokenSource? _stop;
    private Task? _monitoring;
    private TrayController? _tray;
    private CountdownController? _countdown;
    private UpdateController? _updates;
    private bool _quitting;

    /// <summary>Set by Program; null in the designer.</summary>
    internal SingleInstance? SingleInstance { get; init; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // The composition root: the only place that builds the object graph and resolves from the
    // container. Everything else gets what it needs through its constructor.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _services = AppServices.Build(AppArgs.Mock(desktop.Args), SaveToastIcon());

            // The window is not in the container: Avalonia's XAML loader wants a parameterless constructor.
            var viewModel = _services.GetRequiredService<MainWindowViewModel>();
            var window = new MainWindow { DataContext = viewModel };
            window.Closing += OnWindowClosing;

            // The lifetime shows its main window on start. Started with Windows (--hidden), the
            // app goes to the tray only; the window is shown from there.
            if (!AppArgs.Hidden(desktop.Args))
            {
                desktop.MainWindow = window;
            }

            // Closing the window hides it to the tray; only Quit (or Windows shutting down) ends the app.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _updates = new UpdateController(
                window,
                viewModel,
                _services.GetRequiredService<SettingsStore>(),
                _services.GetRequiredService<INotifier>(),
                SingleInstance,
                () => Quit(desktop),
                AppArgs.UpdateServer(desktop.Args));
            window.AboutRequested += (_, _) => _updates.ShowAbout();
            _tray = new TrayController(this, viewModel, window, () => ShowWindow(window), () => ShowAbout(window), () => Quit(desktop));
            _countdown = new CountdownController(viewModel.Shutdown);
            SingleInstance?.ListenForShow(() => Dispatcher.UIThread.Post(() => ShowWindow(window)));

            // Started here, on the UI thread, so the loop updates the view model on the UI thread.
            _stop = new CancellationTokenSource();
            _monitoring = viewModel.RunAsync(_stop.Token); // never throws

            desktop.Exit += OnExit;
            _updates.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Toasts take their header icon from a file. Written on every start, so it follows the app's version.
    private static string? SaveToastIcon()
    {
        try
        {
            string path = Path.Combine(AppPaths.LocalData(), "toast-icon.png");
            StateIcons.SavePng(UpsState.OnMains, path);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // toasts still work, with the default icon
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        // Hide only when the user closes the window. Windows shutting down or logging off must win.
        if (!_quitting && e.CloseReason == WindowCloseReason.WindowClosing && sender is Window window)
        {
            e.Cancel = true;
            window.Hide();
        }
    }

    private static void ShowWindow(Window window)
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    private void ShowAbout(Window window)
    {
        ShowWindow(window); // About is a dialog over it
        _updates?.ShowAbout();
    }

    // Stops the monitoring first, so its last readings reach the history. When Windows ends the
    // app instead (shutdown, logoff), the readings of the last few seconds may be lost; state
    // changes are always saved at once.
    private async void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        _stop?.Cancel();
        if (_monitoring is { } monitoring)
        {
            await Task.WhenAny(monitoring, Task.Delay(TimeSpan.FromSeconds(5)));
        }

        desktop.Shutdown();
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        _stop?.Cancel();
        _countdown?.Dispose();
        _tray?.Dispose();
        _services?.Dispose();
    }
}
