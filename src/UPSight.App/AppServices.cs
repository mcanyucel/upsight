// SPDX-License-Identifier: GPL-3.0-or-later

using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using UPSight.App.Startup;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Rules;
using UPSight.Core.Settings;
using UPSight.Notifications.Windows;
using UPSight.Power.Windows;
using UPSight.Storage.Sqlite;
using UPSight.Transport.Mock;
using UPSight.Transport.WindowsHid;

namespace UPSight.App;

/// <summary>The app's service registrations. Only <see cref="App"/> resolves from the container.</summary>
internal static class AppServices
{
    /// <param name="scenario">The simulated UPS to use (<c>--mock</c>, <c>--mock-outage</c>), or none for the real one.</param>
    /// <param name="toastIconPath">A PNG for the toast header, or null.</param>
    public static ServiceProvider Build(MockScenario scenario, string? toastIconPath)
    {
        ServiceCollection services = new();
        bool mock = scenario != MockScenario.None;

        if (mock)
        {
            services.AddSingleton<IUpsSource>(new MockUpsSource(
                scenario == MockScenario.LongOutage ? MockScenarios.LongOutage : MockScenarios.PowerCut));

            // A simulated power cut must never turn the computer off: the real service is not even registered.
            services.AddSingleton<IShutdownService, SimulatedShutdownService>();

            // Nor may a test run register itself to start with Windows.
            services.AddSingleton<IStartupRegistration, UnavailableStartup>();
        }
        else if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IUpsSource, WindowsHidUpsSource>();
            services.AddSingleton<IShutdownService, WindowsShutdownService>();
            services.AddSingleton<IStartupRegistration>(Environment.ProcessPath is { } path
                ? new RunKeyStartup(path)
                : new UnavailableStartup());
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

        // A simulated power cut must never end up in the real history, and settings tried out on
        // the simulated UPS (a shutdown rule, say) must never reach the real ones.
        services.AddSingleton(_ => OpenHistory(mock ? "history-mock.db" : "history.db"));
        services.AddSingleton(_ => new SettingsStore(Path.Combine(AppPaths.RoamingData(), mock ? "settings-mock.json" : "settings.json")));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<MainWindowViewModel>();

        // ValidateOnBuild: a missing registration fails at startup, not later in the middle of a power cut.
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    // The container disposes it (closing the file) when the app exits.
    private static IHistoryStore OpenHistory(string fileName)
    {
        try
        {
            return new SqliteHistoryStore(Path.Combine(AppPaths.LocalData(), fileName));
        }
        catch (Exception ex) when (ex is DbException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return new UnavailableHistoryStore(ex.Message);
        }
    }

    // When the database cannot be opened: the app still monitors, and says why nothing is saved.
    private sealed class UnavailableHistoryStore(string problem) : IHistoryStore
    {
        public Task AppendAsync(IReadOnlyList<UpsSample> samples, CancellationToken cancellationToken) => Fail();

        public Task PruneAsync(DateTimeOffset now, HistoryRetention retention, CancellationToken cancellationToken) => Fail();

        public Task<IReadOnlyList<HistorySample>> ReadSamplesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Fail<IReadOnlyList<HistorySample>>();

        public Task<IReadOnlyList<MinuteSummary>> ReadMinutesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Fail<IReadOnlyList<MinuteSummary>>();

        public Task<IReadOnlyList<HistoryEvent>> ReadEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Fail<IReadOnlyList<HistoryEvent>>();

        private Task Fail() => Task.FromException(new InvalidOperationException(problem));

        private Task<T> Fail<T>() => Task.FromException<T>(new InvalidOperationException(problem));
    }

    // Turns nothing off; with the simulated UPS.
    private sealed class SimulatedShutdownService : IShutdownService
    {
        public bool IsSimulated => true;

        public bool CanHibernate => true;

        public Task<ShutdownAction> TurnOffAsync(ShutdownAction action) => Task.FromResult(action);
    }

    // With the simulated UPS, or when the app's path is unknown.
    private sealed class UnavailableStartup : IStartupRegistration
    {
        public bool IsAvailable => false;

        public bool IsEnabled => false;

        public void SetEnabled(bool enabled) =>
            throw new InvalidOperationException("Start with Windows is not available with the simulated UPS.");
    }

    // Where toasts are not available.
    private sealed class NoNotifier : INotifier
    {
        public void Notify(UpsNotification notification)
        {
        }
    }
}
