// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.DependencyInjection;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Core.Rules;
using UPSight.Notifications.Windows;
using UPSight.Transport.Mock;
using UPSight.Transport.WindowsHid;

namespace UPSight.App;

/// <summary>The app's service registrations. Only <see cref="App"/> resolves from the container.</summary>
internal static class AppServices
{
    /// <param name="mock">Use the simulated UPS (<c>--mock</c>) instead of a real one.</param>
    /// <param name="toastIconPath">A PNG for the toast header, or null.</param>
    public static ServiceProvider Build(bool mock, string? toastIconPath)
    {
        ServiceCollection services = new();

        if (mock)
        {
            services.AddSingleton<IUpsSource, MockUpsSource>();
        }
        else if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IUpsSource, WindowsHidUpsSource>();
        }
        else
        {
            throw new PlatformNotSupportedException("UPSight reads real UPS units on Windows only so far. Try --mock.");
        }

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            services.AddSingleton<INotifier>(_ => new WindowsToastNotifier(toastIconPath));
        }
        else
        {
            services.AddSingleton<INotifier, NoNotifier>();
        }

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<MainWindowViewModel>();

        // ValidateOnBuild: a missing registration fails at startup, not later in the middle of a power cut.
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    // Where toasts are not available.
    private sealed class NoNotifier : INotifier
    {
        public void Notify(UpsNotification notification)
        {
        }
    }
}
