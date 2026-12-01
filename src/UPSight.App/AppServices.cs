// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.DependencyInjection;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;
using UPSight.Transport.WindowsHid;

namespace UPSight.App;

/// <summary>The app's service registrations. Only <see cref="App"/> resolves from the container.</summary>
internal static class AppServices
{
    /// <param name="mock">Use the simulated UPS (<c>--mock</c>) instead of a real one.</param>
    public static ServiceProvider Build(bool mock)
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

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<MainWindowViewModel>();

        // ValidateOnBuild: a missing registration fails at startup, not later in the middle of a power cut.
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
