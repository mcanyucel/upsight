// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using UPSight.App.Tray;
using UPSight.App.ViewModels;
using UPSight.Core.Monitoring;

namespace UPSight.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private CancellationTokenSource? _stop;
    private TrayController? _tray;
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
            bool mock = desktop.Args?.Contains("--mock", StringComparer.OrdinalIgnoreCase) == true;
            _services = AppServices.Build(mock, SaveToastIcon());

            // The window is not in the container: Avalonia's XAML loader wants a parameterless constructor.
            var viewModel = _services.GetRequiredService<MainWindowViewModel>();
            var window = new MainWindow { DataContext = viewModel };
            window.Closing += OnWindowClosing;
            desktop.MainWindow = window;

            // Closing the window hides it to the tray; only Quit (or Windows shutting down) ends the app.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _tray = new TrayController(this, viewModel, window, () => ShowWindow(window), () => Quit(desktop));
            SingleInstance?.ListenForShow(() => Dispatcher.UIThread.Post(() => ShowWindow(window)));

            // Started here, on the UI thread, so the loop updates the view model on the UI thread.
            _stop = new CancellationTokenSource();
            _ = viewModel.RunAsync(_stop.Token);

            desktop.Exit += OnExit;
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Toasts take their header icon from a file. Written on every start, so it follows the app's version.
    private static string? SaveToastIcon()
    {
        try
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UPSight");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "toast-icon.png");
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

    private void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _quitting = true;
        desktop.Shutdown();
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        _stop?.Cancel();
        _tray?.Dispose();
        _services?.Dispose();
    }
}
