// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using UPSight.App.ViewModels;

namespace UPSight.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private CancellationTokenSource? _stop;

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
            _services = AppServices.Build(mock);

            // The window is not in the container: Avalonia's XAML loader wants a parameterless constructor.
            var viewModel = _services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = viewModel };

            // Started here, on the UI thread, so the loop updates the view model on the UI thread.
            _stop = new CancellationTokenSource();
            _ = viewModel.RunAsync(_stop.Token);

            desktop.Exit += OnExit;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        _stop?.Cancel();
        _services?.Dispose();
    }
}
