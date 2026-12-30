// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.App.ViewModels;
using UPSight.Core.History;
using UPSight.Core.Settings;

namespace UPSight.App.Tests.ViewModels;

public sealed class SettingsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("upsight-tests-").FullName;
    private readonly FakeStartup _startup = new();

    private string SettingsPath => Path.Combine(_folder, "settings.json");

    [Fact]
    public void Shows_the_saved_settings()
    {
        SettingsViewModel settings = Create(Store());

        Assert.Equal("10", settings.PollInterval);
        Assert.Equal(string.Empty, settings.RatingVa);
        Assert.Equal(string.Empty, settings.RatingW);
        Assert.True(settings.Notifications);
        Assert.Equal("7", settings.HistoryDays);
        Assert.Equal("30", settings.MinuteHistoryDays);
        Assert.True(settings.ModeOff);
        Assert.True(settings.ActionShutdown);
        Assert.Equal("5", settings.OnBatteryMinutes);
        Assert.Equal("5", settings.LowBatteryReadings);
        Assert.Equal("60", settings.CountdownSeconds);
        Assert.False(settings.StartWithWindows);
        Assert.False(settings.HasChanges);
        Assert.False(settings.CanSave);
        Assert.Empty(settings.Problems);
        Assert.Null(settings.Status);
    }

    [Fact]
    public void An_edit_takes_effect_only_on_save()
    {
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);

        settings.PollInterval = "20";

        Assert.True(settings.HasChanges);
        Assert.True(settings.CanSave);
        Assert.Equal(TimeSpan.FromSeconds(10), store.Current.PollInterval);

        settings.Save();

        Assert.Equal(TimeSpan.FromSeconds(20), store.Current.PollInterval);
        Assert.Equal(TimeSpan.FromSeconds(20), Store().Current.PollInterval); // on disk
        Assert.False(settings.HasChanges);
        Assert.Equal($"Saved at {At(T0)}.", settings.Status);
    }

    [Fact]
    public void A_save_keeps_the_update_choices()
    {
        SettingsStore store = Store();
        store.Save(store.Current with { CheckForUpdates = true, SkippedVersion = "9.0.0" });
        SettingsViewModel settings = Create(store);

        settings.PollInterval = "20";
        settings.Save();

        Assert.True(store.Current.CheckForUpdates);
        Assert.Equal("9.0.0", store.Current.SkippedVersion);
    }

    [Fact]
    public void Revert_drops_the_edits()
    {
        SettingsViewModel settings = Create(Store());
        settings.PollInterval = "abc";
        settings.ModeOn = true;

        settings.Revert();

        Assert.Equal("10", settings.PollInterval);
        Assert.True(settings.ModeOff);
        Assert.False(settings.HasChanges);
        Assert.Empty(settings.Problems);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("61")]
    [InlineData("2.5")]
    [InlineData("abc")]
    [InlineData("")]
    public void Checks_the_numbers_as_they_are_typed(string typed)
    {
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);

        settings.PollInterval = typed;
        settings.Save();

        Assert.Equal(["Poll interval: must be a whole number from 2 to 60 s."], settings.Problems);
        Assert.Equal("Poll interval: must be a whole number from 2 to 60 s.", settings.ProblemText);
        Assert.True(settings.HasChanges);
        Assert.False(settings.CanSave);
        Assert.Equal(TimeSpan.FromSeconds(10), store.Current.PollInterval); // not saved
    }

    [Fact]
    public void Lists_every_problem()
    {
        SettingsViewModel settings = Create(Store());

        settings.HistoryDays = "0";
        settings.CountdownSeconds = "5";
        settings.RatingVa = "600";
        settings.RatingW = "900";

        Assert.Equal(
            [
                "UPS rating: the watts cannot be more than the VA.",
                "Raw history: must be a whole number from 1 to 90 days.",
                "Countdown: must be a whole number from 15 to 600 s.",
            ],
            settings.Problems);
    }

    [Fact]
    public void Saves_the_rating_and_clears_it_when_emptied()
    {
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);

        settings.RatingVa = "1500";
        settings.RatingW = " 900 ";
        settings.Save();

        Assert.Equal((1500, 900), (store.Current.RatingVa, store.Current.RatingW));
        Assert.Equal("900", settings.RatingW);

        settings.RatingVa = string.Empty;
        settings.RatingW = "  ";
        settings.Save();

        Assert.Equal((null, null), (store.Current.RatingVa, store.Current.RatingW));
    }

    [Fact]
    public void Saves_the_shutdown_rule_and_the_history_times()
    {
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);

        settings.ModeDryRun = true;
        settings.ActionHibernate = true;
        settings.OnBatteryMinutes = "3";
        settings.LowBatteryReadings = "4";
        settings.CountdownSeconds = "30";
        settings.HistoryDays = "14";
        settings.MinuteHistoryDays = "365";
        settings.Save();

        Assert.Equal(
            new ShutdownSettings
            {
                Mode = ShutdownMode.DryRun,
                Action = ShutdownAction.Hibernate,
                OnBatteryFor = TimeSpan.FromMinutes(3),
                LowBatteryReadings = 4,
                Countdown = TimeSpan.FromSeconds(30),
            },
            store.Current.Shutdown);
        Assert.Equal(new HistoryRetention(TimeSpan.FromDays(14), TimeSpan.FromDays(365)), store.Current.Retention);
        Assert.False(settings.ModeOff);
        Assert.False(settings.ActionShutdown);
    }

    [Fact]
    public void Turns_start_with_windows_on_and_off()
    {
        SettingsViewModel settings = Create(Store());

        settings.StartWithWindows = true;
        settings.Save();
        Assert.True(_startup.IsEnabled);

        settings.StartWithWindows = false;
        settings.Save();
        Assert.False(_startup.IsEnabled);
    }

    [Fact]
    public void Shows_start_with_windows_as_the_registry_has_it()
    {
        _startup.IsEnabled = true;

        Assert.True(Create(Store()).StartWithWindows);
    }

    [Fact]
    public void Keeps_the_tick_when_the_registry_refuses_it()
    {
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);
        _startup.Refusal = "Access is denied.";

        settings.PollInterval = "20";
        settings.StartWithWindows = true;
        settings.Save();

        Assert.Equal(TimeSpan.FromSeconds(20), store.Current.PollInterval); // the file is saved
        Assert.Equal($"Saved at {At(T0)}, but start with Windows was not changed: Access is denied.", settings.Status);
        Assert.True(settings.StartWithWindows);
        Assert.True(settings.HasChanges); // so Save can try again

        _startup.Refusal = null;
        settings.Save();

        Assert.True(_startup.IsEnabled);
        Assert.False(settings.HasChanges);
    }

    [Fact]
    public void Start_with_windows_is_not_offered_for_the_simulated_ups()
    {
        FakeStartup unavailable = new() { IsAvailable = false, IsEnabled = true };

        SettingsViewModel settings = new(Store(), unavailable, new Clock(), canHibernate: true, simulatedUps: true);

        Assert.False(settings.CanStartWithWindows);
        Assert.False(settings.StartWithWindows);
        Assert.True(settings.IsSimulated);
    }

    [Fact]
    public void A_change_made_elsewhere_keeps_the_edits()
    {
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);
        settings.PollInterval = "20";

        store.Save(store.Current with { Notifications = false }); // the tray's Pause notifications

        Assert.False(settings.Notifications);
        Assert.Equal("20", settings.PollInterval);
        Assert.True(settings.HasChanges);

        settings.Save();

        Assert.False(store.Current.Notifications);
        Assert.Equal(TimeSpan.FromSeconds(20), store.Current.PollInterval);
    }

    [Fact]
    public void Shows_what_was_wrong_in_the_settings_file()
    {
        File.WriteAllText(SettingsPath, "{ \"pollIntervalSeconds\": 1 }");

        SettingsViewModel settings = Create(Store());

        Assert.StartsWith("Some settings in settings.json were wrong", settings.Status, StringComparison.Ordinal);
        Assert.Equal("10", settings.PollInterval);
    }

    [Fact]
    public void Says_when_the_file_cannot_be_written()
    {
        Directory.CreateDirectory(SettingsPath); // a folder where the file should be
        SettingsStore store = Store();
        SettingsViewModel settings = Create(store);

        settings.PollInterval = "20";
        settings.Save();

        Assert.StartsWith("Settings not saved: ", settings.Status, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromSeconds(10), store.Current.PollInterval);
        Assert.True(settings.HasChanges);
    }

    [Fact]
    public void Names_the_allowed_values()
    {
        SettingsViewModel settings = Create(Store());

        Assert.Equal("2 to 60", settings.PollIntervalRange);
        Assert.Equal("15 to 600", settings.CountdownSecondsRange);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private SettingsStore Store() => new(SettingsPath);

    private SettingsViewModel Create(SettingsStore store) => new(store, _startup, new Clock(), canHibernate: true, simulatedUps: false);

    // A local time as the view model shows it (the clock's zone is UTC).
    private static string At(DateTimeOffset time) => time.ToString("T", CultureInfo.CurrentCulture);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => T0;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
