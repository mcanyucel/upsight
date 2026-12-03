// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Core.Rules;
using UPSight.Core.Settings;

namespace UPSight.App.Tests.ViewModels;

public sealed class ShutdownViewModelTests : IDisposable
{
    private const UpsStatusFlags Mains = UpsStatusFlags.StandbyType;
    private const UpsStatusFlags Battery = UpsStatusFlags.UtilityFail | UpsStatusFlags.StandbyType;
    private const UpsStatusFlags BatteryLow = Battery | UpsStatusFlags.BatteryLow;

    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("upsight-tests-").FullName;
    private readonly Clock _clock = new();
    private readonly RecordingNotifier _notifier = new();

    [Fact]
    public void Does_nothing_while_the_rule_is_off()
    {
        FakeShutdownService service = new();
        ShutdownViewModel shutdown = Create(new ShutdownSettings(), service);

        Outage(shutdown, until: 3600);
        Tick(shutdown, 3700);

        Assert.False(shutdown.IsCountingDown);
        Assert.Empty(_notifier.Shown);
        Assert.Empty(service.Requests);
        Assert.Null(shutdown.Status);
    }

    [Fact]
    public void Shows_the_countdown_and_warns_with_a_toast()
    {
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, new FakeShutdownService());

        Outage(shutdown, until: 300);

        Assert.True(shutdown.IsCountingDown);
        Assert.False(shutdown.IsDryRun);
        Assert.Equal("Shutting down in 60 s", shutdown.Headline);
        Assert.Equal("The UPS has been on battery for 5 min.", shutdown.Reason);
        UpsNotification toast = Assert.Single(_notifier.Shown);
        Assert.Equal("Shutting down in 60 s", toast.Title);
        Assert.Equal("The UPS has been on battery for 5 min. Save your work, or cancel in UPSight.", toast.Body);

        Tick(shutdown, 318.5);

        Assert.Equal("Shutting down in 42 s", shutdown.Headline);
    }

    [Fact]
    public async Task Shuts_down_when_the_countdown_ends()
    {
        FakeShutdownService service = new();
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, service);
        Outage(shutdown, until: 300);

        Tick(shutdown, 360);
        await Task.Yield();

        Assert.Equal([ShutdownAction.Shutdown], service.Requests);
        Assert.False(shutdown.IsCountingDown);
        Assert.Equal($"Windows is shutting down ({At(360)}).", shutdown.Status);
    }

    [Fact]
    public void Says_when_hibernating_failed_and_it_shut_down_instead()
    {
        FakeShutdownService service = new() { Outcome = ShutdownAction.Shutdown };
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On, Action = ShutdownAction.Hibernate }, service);
        Outage(shutdown, until: 300);
        Assert.Equal("Hibernating in 60 s", shutdown.Headline);

        Tick(shutdown, 360);

        Assert.Equal([ShutdownAction.Hibernate], service.Requests);
        Assert.Equal($"Hibernation failed, so Windows is shutting down ({At(360)}).", shutdown.Status);
    }

    [Fact]
    public void A_dry_run_only_says_what_it_would_do()
    {
        FakeShutdownService service = new();
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.DryRun }, service);

        Outage(shutdown, until: 300);

        Assert.True(shutdown.IsDryRun);
        Assert.Equal("Dry run: shutting down in 60 s", shutdown.Headline);
        Assert.Equal("Dry run: the computer will not be turned off.", shutdown.DryRunNote);

        Tick(shutdown, 360);

        Assert.Empty(service.Requests);
        Assert.Equal($"Dry run at {At(360)}: the computer would shut down now.", shutdown.Status);
        Assert.Equal("Dry run: the computer would shut down now", _notifier.Shown[^1].Title);
    }

    [Theory]
    [InlineData(true, false)] // the simulated UPS
    [InlineData(false, true)] // the simulated shutdown service
    public void Never_turns_off_the_computer_for_a_simulated_ups(bool simulatedUps, bool simulatedService)
    {
        FakeShutdownService service = new() { IsSimulated = simulatedService };
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, service, simulatedUps);

        Outage(shutdown, until: 300);
        Assert.Equal("Simulated: shutting down in 60 s", shutdown.Headline);
        Assert.Equal("Simulated UPS: the computer will not be turned off.", shutdown.DryRunNote);
        Tick(shutdown, 360);

        Assert.Empty(service.Requests);
        Assert.Equal($"Simulated at {At(360)}: the computer would shut down now.", shutdown.Status);
    }

    [Fact]
    public void Cancel_stops_the_countdown()
    {
        FakeShutdownService service = new();
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, service);
        Outage(shutdown, until: 300);

        _clock.Now = T0.AddSeconds(310);
        shutdown.Cancel();
        Tick(shutdown, 400);

        Assert.False(shutdown.IsCountingDown);
        Assert.Equal($"Countdown cancelled at {At(310)}.", shutdown.Status);
        Assert.Empty(service.Requests);
    }

    [Fact]
    public void Power_coming_back_stops_the_countdown()
    {
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, new FakeShutdownService());
        Outage(shutdown, until: 300);

        _clock.Now = T0.AddSeconds(320);
        shutdown.Observe(Good(320, Mains));

        Assert.False(shutdown.IsCountingDown);
        Assert.Equal($"Countdown stopped at {At(320)}: power is back.", shutdown.Status);
    }

    [Fact]
    public void Names_low_battery_as_the_reason()
    {
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, new FakeShutdownService());

        for (int second = 0; second <= 8; second += 2)
        {
            shutdown.Observe(Good(second, BatteryLow));
        }

        Assert.True(shutdown.IsCountingDown);
        Assert.Equal("The UPS battery is low.", shutdown.Reason);
    }

    [Fact]
    public void Warns_even_while_notifications_are_paused()
    {
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, new FakeShutdownService(), notifications: false);

        Outage(shutdown, until: 300);

        Assert.Single(_notifier.Shown);
    }

    [Fact]
    public void Says_when_windows_refused_to_shut_down()
    {
        ShutdownViewModel shutdown = Create(new ShutdownSettings { Mode = ShutdownMode.On }, new FakeShutdownService { Refusal = "Access is denied." });
        Outage(shutdown, until: 300);

        Tick(shutdown, 360);

        Assert.Equal("Shutdown failed: Access is denied.", shutdown.Status);
        Assert.Equal("Shutdown failed", _notifier.Shown[^1].Title);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private ShutdownViewModel Create(ShutdownSettings rule, FakeShutdownService service, bool simulatedUps = false, bool notifications = true)
    {
        SettingsStore settings = new(Path.Combine(_folder, "settings.json"));
        settings.Save(AppSettings.Default with { Shutdown = rule, Notifications = notifications });
        ShutdownViewModel shutdown = new(service, _notifier, settings, _clock, simulatedUps);
        shutdown.Begin(24);
        return shutdown;
    }

    // On battery from 0 s, a reading every 2 s up to the given second (the clock follows).
    private void Outage(ShutdownViewModel shutdown, int until)
    {
        for (int second = 0; second <= until; second += 2)
        {
            _clock.Now = T0.AddSeconds(second);
            shutdown.Observe(Good(second, Battery));
        }
    }

    private void Tick(ShutdownViewModel shutdown, double second)
    {
        _clock.Now = T0.AddSeconds(second);
        shutdown.Tick();
    }

    // A local time as the view model shows it (the clock's zone is UTC).
    private static string At(double second) => T0.AddSeconds(second).ToString("T", CultureInfo.CurrentCulture);

    private static UpsSample Good(double second, UpsStatusFlags flags)
    {
        UpsStatus status = new(0, 0, 220, 20, 0, 26.0, 29, flags, "raw");
        return new UpsSample(T0.AddSeconds(second), status, "raw", null, UpsStateTracker.FromFlags(flags), null);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = T0;

        public override DateTimeOffset GetUtcNow() => Now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class RecordingNotifier : INotifier
    {
        public List<UpsNotification> Shown { get; } = [];

        public void Notify(UpsNotification notification) => Shown.Add(notification);
    }
}
