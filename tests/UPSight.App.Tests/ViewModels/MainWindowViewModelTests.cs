// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Globalization;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Core.Rules;
using UPSight.Transport.Mock;

namespace UPSight.App.Tests.ViewModels;

// No Avalonia here: the view model only needs a UPS source and a clock.
public sealed class MainWindowViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("upsight-tests-").FullName;

    private const string OnMains = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";
    private const string OnBattery = "(000.0 000.0 220.0 014 00.0 26.3 29.0 10001000\r";

    [Fact]
    public void Says_in_the_title_when_the_ups_is_simulated()
    {
        Assert.Equal("UPSight (simulated UPS)", new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System).Title);
        Assert.Equal("UPSight", new MainWindowViewModel(new NoUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System).Title);
    }

    [Fact]
    public async Task Shows_why_there_is_no_ups()
    {
        var viewModel = new MainWindowViewModel(new NoUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        await viewModel.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(NoUpsSource.Problem, viewModel.Message);
        Assert.Equal(UpsState.Unknown, viewModel.State);
        Assert.Equal("Connecting...", viewModel.StateText);
    }

    [Fact]
    public async Task Shows_the_first_reading_of_the_simulated_ups_and_stops_when_cancelled()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // flows into the awaits below
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Updated))
            {
                stop.Cancel(); // the first reading is in
            }
        };

        await viewModel.RunAsync(stop.Token); // returns quietly when cancelled

        Assert.Equal(UpsState.OnMains, viewModel.State);
        Assert.Equal("On mains", viewModel.StateText);
        Assert.Null(viewModel.Message);
        Assert.Equal("227.0 V", viewModel.Input);
        Assert.Equal("12 %", viewModel.Load);
        Assert.Equal("49.9 Hz", viewModel.Frequency);
        Assert.Equal("27.1 V", viewModel.Battery);
        Assert.Equal("Full", viewModel.BatteryLevelText);
        Assert.Equal("Mock UPS", viewModel.Device);

        // Read once before the status loop, from the I and F replies.
        Assert.Equal("V3.8", viewModel.Firmware);
        Assert.Equal("24.0 V", viewModel.NominalBattery);
        Assert.Equal("(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\\r", viewModel.RawReply);
        Assert.Equal("00001000  (StandbyType)", viewModel.Flags);
        Assert.StartsWith("since ", viewModel.StateSince, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_the_readings_even_when_stopped_at_once()
    {
        var history = new MemoryHistoryStore();
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), history, Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        await RunUntilFirstReadingAsync(viewModel);

        UpsSample saved = Assert.Single(history.Samples);
        Assert.Equal(UpsState.OnMains, saved.State);
        Assert.Equal(new UpsStateChange(UpsState.Unknown, UpsState.OnMains), saved.Change);
        Assert.Null(viewModel.HistoryProblem);
    }

    [Fact]
    public async Task Keeps_monitoring_when_the_history_cannot_be_saved()
    {
        var history = new MemoryHistoryStore { Problem = "disk full" };
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), history, Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        await RunUntilFirstReadingAsync(viewModel);

        Assert.Equal("History not saved: disk full", viewModel.HistoryProblem);
        Assert.Equal(UpsState.OnMains, viewModel.State);
        Assert.Null(viewModel.Message);
    }

    [Fact]
    public void Shows_ok_charging_on_mains_below_float_and_ok_on_battery()
    {
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);
        Assert.True(RatingParser.TryParse("#   .   .  24.00   . \r", out UpsRating? rating));
        viewModel.ApplyRating(rating);

        // Reading 75 of the capture: mains back, battery at 25.4 V and recharging.
        viewModel.Apply(Sample("(000.0 000.0 220.0 026 50.0 25.4 29.0 00001000\r", UpsState.OnMains));
        Assert.Equal("OK, charging", viewModel.BatteryLevelText);

        viewModel.Apply(Sample("(000.0 000.0 220.0 027 00.0 25.0 29.0 10001000\r", UpsState.OnBattery));
        Assert.Equal("OK", viewModel.BatteryLevelText);
    }

    [Fact]
    public void Raises_property_changed_for_the_state_text_too()
    {
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        Assert.Contains(nameof(MainWindowViewModel.State), changed);
        Assert.Contains(nameof(MainWindowViewModel.StateText), changed);
        Assert.Equal("On battery", viewModel.StateText);
    }

    [Fact]
    public void A_failed_reading_keeps_the_last_values_and_shows_the_error()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);
        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        viewModel.Apply(new UpsSample(DateTimeOffset.UtcNow, null, null, "timed out", UpsState.CommLost, null));

        Assert.Equal("UPS not answering", viewModel.StateText);
        Assert.Equal("timed out", viewModel.Message);
        Assert.Equal("0.0 V", viewModel.Input);
        Assert.Equal("26.3 V", viewModel.Battery);
    }

    [Fact]
    public void Formats_numbers_in_the_users_language()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        Assert.Equal("26,3 V", viewModel.Battery);
    }

    private static UpsSample Sample(string reply, UpsState state, UpsStateChange? change = null)
    {
        Assert.True(StatusParser.TryParse(reply, out UpsStatus? status));
        return new UpsSample(DateTimeOffset.UtcNow, status, reply, null, state, change);
    }

    [Fact]
    public void Notifies_a_power_cut_and_marks_a_simulated_one()
    {
        var notifier = new RecordingNotifier();
        var viewModel = new MainWindowViewModel(new MockUpsSource(), notifier, new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        viewModel.Apply(Sample(OnMains, UpsState.OnMains, new UpsStateChange(UpsState.Unknown, UpsState.OnMains)));
        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)));
        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        // Starting on mains is not worth a toast; the power cut is, once.
        UpsNotification notification = Assert.Single(notifier.Shown);
        Assert.Equal("Simulated: Power cut", notification.Title);
    }

    [Fact]
    public void A_real_ups_gets_the_plain_title()
    {
        var notifier = new RecordingNotifier();
        var viewModel = new MainWindowViewModel(new RealLookingSource(), notifier, new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)));

        Assert.Equal("Power cut", Assert.Single(notifier.Shown).Title);
    }

    [Fact]
    public void Shows_nothing_while_notifications_are_paused()
    {
        var notifier = new RecordingNotifier();
        var viewModel = new MainWindowViewModel(new MockUpsSource(), notifier, new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System)
        {
            NotificationsPaused = true,
        };

        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)));

        Assert.Empty(notifier.Shown);
    }

    [Fact]
    public void Pausing_notifications_is_saved_for_the_next_start()
    {
        SettingsStore settings = Settings();
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), settings, new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        viewModel.NotificationsPaused = true;

        Assert.False(settings.Current.Notifications);
        var next = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);
        Assert.True(next.NotificationsPaused);
        Assert.Null(next.SettingsProblem);
    }

    [Fact]
    public void Shows_what_was_wrong_in_the_settings_file()
    {
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ \"notifications\": \"yes\" }");

        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        Assert.Contains("notifications", viewModel.SettingsProblem, StringComparison.Ordinal);
        Assert.False(viewModel.NotificationsPaused); // the default
    }

    [Fact]
    public void Shows_the_load_in_watts_once_the_rating_is_saved()
    {
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);
        viewModel.Apply(Sample(OnMains, UpsState.OnMains)); // 12 % load
        Assert.Null(viewModel.LoadWatts);
        Assert.Equal("Not entered (Settings tab)", viewModel.Rating);

        viewModel.Settings.RatingVa = "1500";
        viewModel.Settings.RatingW = "900";
        viewModel.Settings.Save();

        Assert.Equal("about 108 W", viewModel.LoadWatts);
        Assert.Equal("1500 VA / 900 W", viewModel.Rating);
    }

    [Fact]
    public void Notifications_turned_off_in_the_settings_tab_pause_them()
    {
        var notifier = new RecordingNotifier();
        var viewModel = new MainWindowViewModel(new MockUpsSource(), notifier, new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        viewModel.Settings.Notifications = false;
        Assert.False(viewModel.NotificationsPaused); // not saved yet
        viewModel.Settings.Save();

        Assert.True(viewModel.NotificationsPaused);
        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)));
        Assert.Empty(notifier.Shown);
    }

    [Fact]
    public void A_pause_from_the_tray_shows_in_the_settings_tab()
    {
        var viewModel = new MainWindowViewModel(new MockUpsSource(), new RecordingNotifier(), new MemoryHistoryStore(), Settings(), new FakeShutdownService(), new FakeStartup(), TimeProvider.System);

        viewModel.NotificationsPaused = true;

        Assert.False(viewModel.Settings.Notifications);
        Assert.False(viewModel.Settings.HasChanges);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private SettingsStore Settings() => new(Path.Combine(_folder, "settings.json"));

    // Runs the view model and stops it as soon as the first reading is shown.
    private static async Task RunUntilFirstReadingAsync(MainWindowViewModel viewModel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Updated))
            {
                stop.Cancel();
            }
        };

        await viewModel.RunAsync(stop.Token);
    }

    // Like the SQLite store, it refuses work once its token is cancelled.
    private sealed class MemoryHistoryStore : IHistoryStore
    {
        public string? Problem { get; init; }

        public List<UpsSample> Samples { get; } = [];

        public Task AppendAsync(IReadOnlyList<UpsSample> samples, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Problem is not null)
            {
                throw new IOException(Problem);
            }

            Samples.AddRange(samples);
            return Task.CompletedTask;
        }

        public Task PruneAsync(DateTimeOffset now, HistoryRetention retention, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<HistorySample>> ReadSamplesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<HistorySample>>([]);

        public Task<IReadOnlyList<MinuteSummary>> ReadMinutesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MinuteSummary>>([]);

        public Task<IReadOnlyList<HistoryEvent>> ReadEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<HistoryEvent>>([]);
    }

    private sealed class RecordingNotifier : INotifier
    {
        public List<UpsNotification> Shown { get; } = [];

        public void Notify(UpsNotification notification) => Shown.Add(notification);
    }

    // Says it is a real UPS, without opening anything.
    private sealed class RealLookingSource : IUpsSource
    {
        public bool IsSimulated => false;

        public UpsOpenResult OpenFirst() => new(null, 0, "not used");
    }

    private sealed class NoUpsSource : IUpsSource
    {
        public const string Problem = "No UPS found (test).";

        public bool IsSimulated => false;

        public UpsOpenResult OpenFirst() => new(null, 0, Problem);
    }
}
