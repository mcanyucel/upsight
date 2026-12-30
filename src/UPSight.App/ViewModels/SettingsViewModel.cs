// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Globalization;
using System.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using UPSight.App.Startup;
using UPSight.Core.History;
using UPSight.Core.Settings;

namespace UPSight.App.ViewModels;

/// <summary>
/// The Settings tab: a draft of the settings, checked as it is typed, that takes effect only on
/// Save. Revert goes back to the saved settings. Use it on the UI thread only.
/// </summary>
/// <remarks>
/// The settings can also change elsewhere (the tray's Pause notifications). Then the fields the
/// user has not edited follow the new saved values; the edited ones stay as typed.
/// </remarks>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly HashSet<string> DraftFields =
    [
        nameof(PollInterval), nameof(RatingVa), nameof(RatingW), nameof(Notifications), nameof(HistoryDays),
        nameof(MinuteHistoryDays), nameof(Mode), nameof(Action), nameof(OnBatteryMinutes), nameof(LowBatteryReadings),
        nameof(CountdownSeconds), nameof(StartWithWindows),
    ];

    private readonly SettingsStore _store;
    private readonly IStartupRegistration _startup;
    private readonly TimeProvider _time;
    private Draft _saved;
    private AppSettings? _valid; // the draft as settings, when it has no problems
    private bool _showing;
    private bool _saving;

    /// <param name="canHibernate">Whether Windows has hibernation turned on.</param>
    /// <param name="simulatedUps">True with the simulated UPS: the shutdown rule never turns the computer off.</param>
    public SettingsViewModel(SettingsStore store, IStartupRegistration startup, TimeProvider time, bool canHibernate, bool simulatedUps)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _startup = startup;
        _time = time;
        CanHibernate = canHibernate;
        IsSimulated = simulatedUps;
        _saved = Draft.From(store.Current, startup.IsAvailable && startup.IsEnabled);
        Show(_saved);
        Status = store.Problem;
        store.Changed += OnStoreChanged;
    }

    public bool CanHibernate { get; }

    /// <summary>True with the simulated UPS: <see cref="ShutdownMode.On"/> then behaves like a dry run.</summary>
    public bool IsSimulated { get; }

    /// <summary>False with the simulated UPS.</summary>
    public bool CanStartWithWindows => _startup.IsAvailable;

    // The allowed values, such as "2 to 60", for the notes next to the fields.
    public string PollIntervalRange => RangeText(SettingLimits.PollIntervalSeconds);

    public string HistoryDaysRange => RangeText(SettingLimits.HistoryDays);

    public string MinuteHistoryDaysRange => RangeText(SettingLimits.MinuteHistoryDays);

    public string OnBatteryMinutesRange => RangeText(SettingLimits.OnBatteryMinutes);

    public string LowBatteryReadingsRange => RangeText(SettingLimits.LowBatteryReadings);

    public string CountdownSecondsRange => RangeText(SettingLimits.CountdownSeconds);

    /// <summary>Seconds between readings on mains.</summary>
    [ObservableProperty]
    public partial string PollInterval { get; set; } = string.Empty;

    /// <summary>Empty when not entered.</summary>
    [ObservableProperty]
    public partial string RatingVa { get; set; } = string.Empty;

    /// <summary>Empty when not entered.</summary>
    [ObservableProperty]
    public partial string RatingW { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool Notifications { get; set; }

    [ObservableProperty]
    public partial string HistoryDays { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MinuteHistoryDays { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeOff), nameof(ModeDryRun), nameof(ModeOn))]
    public partial ShutdownMode Mode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionShutdown), nameof(ActionHibernate))]
    public partial ShutdownAction Action { get; set; }

    [ObservableProperty]
    public partial string OnBatteryMinutes { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LowBatteryReadings { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountdownSeconds { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    // For the radio buttons, one per value.
    public bool ModeOff { get => Mode == ShutdownMode.Off; set => SetIf(value, () => Mode = ShutdownMode.Off); }

    public bool ModeDryRun { get => Mode == ShutdownMode.DryRun; set => SetIf(value, () => Mode = ShutdownMode.DryRun); }

    public bool ModeOn { get => Mode == ShutdownMode.On; set => SetIf(value, () => Mode = ShutdownMode.On); }

    public bool ActionShutdown { get => Action == ShutdownAction.Shutdown; set => SetIf(value, () => Action = ShutdownAction.Shutdown); }

    public bool ActionHibernate { get => Action == ShutdownAction.Hibernate; set => SetIf(value, () => Action = ShutdownAction.Hibernate); }

    /// <summary>What is wrong with the draft, one line per value. Empty when it can be saved.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Problems { get; private set; } = [];

    /// <summary>The problems as lines of text, or null when there are none.</summary>
    [ObservableProperty]
    public partial string? ProblemText { get; private set; }

    /// <summary>True when the draft differs from the saved settings.</summary>
    [ObservableProperty]
    public partial bool HasChanges { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    /// <summary>The last save, or what went wrong, such as "Saved at 14:03:27.". Null at first if all is well.</summary>
    [ObservableProperty]
    public partial string? Status { get; private set; }

    /// <summary>Saves the draft, if it has changes and no problems.</summary>
    public void Save()
    {
        if (!CanSave || _valid is not { } settings)
        {
            return;
        }

        try
        {
            _saving = true;
            _store.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Settings not saved: {ex.Message}";
            return;
        }
        finally
        {
            _saving = false;
        }

        string? startupProblem = null;
        if (StartWithWindows != _saved.StartWithWindows)
        {
            try
            {
                _startup.SetEnabled(StartWithWindows);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
            {
                startupProblem = ex.Message;
            }
        }

        // The tick stays as the user set it when the registry refused it, so Save can try again.
        bool wanted = StartWithWindows;
        _saved = Draft.From(_store.Current, _startup.IsAvailable && _startup.IsEnabled);
        Show(startupProblem is null ? _saved : _saved with { StartWithWindows = wanted });
        string at = _time.GetLocalNow().ToString("T", CultureInfo.CurrentCulture);
        Status = startupProblem is null
            ? $"Saved at {at}."
            : $"Saved at {at}, but start with Windows was not changed: {startupProblem}";
    }

    /// <summary>Drops the draft's changes.</summary>
    public void Revert()
    {
        Show(_saved);
        Status = null;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_showing && e.PropertyName is { } name && DraftFields.Contains(name))
        {
            Refresh();
        }
    }

    private static string RangeText(SettingRange range) => string.Create(CultureInfo.CurrentCulture, $"{range.Min} to {range.Max}");

    private static void SetIf(bool value, System.Action set)
    {
        if (value)
        {
            set();
        }
    }

    private void OnStoreChanged(object? sender, EventArgs e)
    {
        if (_saving)
        {
            return; // Save shows the result itself
        }

        Draft fresh = Draft.From(_store.Current, _saved.StartWithWindows);
        Draft merged = Draft.Merge(Snapshot(), _saved, fresh);
        _saved = fresh;
        Show(merged);
    }

    private void Show(Draft draft)
    {
        _showing = true;
        try
        {
            PollInterval = draft.PollInterval;
            RatingVa = draft.RatingVa;
            RatingW = draft.RatingW;
            Notifications = draft.Notifications;
            HistoryDays = draft.HistoryDays;
            MinuteHistoryDays = draft.MinuteHistoryDays;
            Mode = draft.Mode;
            Action = draft.Action;
            OnBatteryMinutes = draft.OnBatteryMinutes;
            LowBatteryReadings = draft.LowBatteryReadings;
            CountdownSeconds = draft.CountdownSeconds;
            StartWithWindows = draft.StartWithWindows;
        }
        finally
        {
            _showing = false;
        }

        Refresh();
    }

    private Draft Snapshot() => new(
        PollInterval, RatingVa, RatingW, Notifications, HistoryDays, MinuteHistoryDays, Mode, Action,
        OnBatteryMinutes, LowBatteryReadings, CountdownSeconds, StartWithWindows);

    private void Refresh()
    {
        List<string> problems = [];
        AppSettings settings = Build(problems);
        _valid = problems.Count == 0 ? settings : null;
        Problems = problems;
        ProblemText = problems.Count == 0 ? null : string.Join(Environment.NewLine, problems);
        HasChanges = Snapshot() != _saved;
        CanSave = HasChanges && _valid is not null;
    }

    // The draft as settings. A field that is not a whole number adds its problem and keeps its
    // saved value, so the checks of the settings do not report it twice.
    private AppSettings Build(List<string> problems)
    {
        AppSettings saved = _store.Current;
        int poll = Whole(PollInterval, SettingLimits.PollIntervalSeconds, (int)saved.PollInterval.TotalSeconds, problems);
        int? va = Optional(RatingVa, SettingLimits.RatingVa, saved.RatingVa, problems);
        int? w = Optional(RatingW, SettingLimits.RatingW, saved.RatingW, problems);
        int days = Whole(HistoryDays, SettingLimits.HistoryDays, (int)saved.Retention.Samples.TotalDays, problems);
        int minuteDays = Whole(MinuteHistoryDays, SettingLimits.MinuteHistoryDays, (int)saved.Retention.Minutes.TotalDays, problems);
        int onBattery = Whole(OnBatteryMinutes, SettingLimits.OnBatteryMinutes, (int)saved.Shutdown.OnBatteryFor.TotalMinutes, problems);
        int readings = Whole(LowBatteryReadings, SettingLimits.LowBatteryReadings, saved.Shutdown.LowBatteryReadings, problems);
        int countdown = Whole(CountdownSeconds, SettingLimits.CountdownSeconds, (int)saved.Shutdown.Countdown.TotalSeconds, problems);

        // "with": settings that have no field here (the update choices) stay as they are.
        AppSettings settings = saved with
        {
            PollInterval = TimeSpan.FromSeconds(poll),
            RatingVa = va,
            RatingW = w,
            Notifications = Notifications,
            Retention = new HistoryRetention(TimeSpan.FromDays(days), TimeSpan.FromDays(minuteDays)),
            Shutdown = new ShutdownSettings
            {
                Mode = Mode,
                Action = Action,
                OnBatteryFor = TimeSpan.FromMinutes(onBattery),
                LowBatteryReadings = readings,
                Countdown = TimeSpan.FromSeconds(countdown),
            },
        };
        problems.AddRange(settings.Validate());
        return settings;
    }

    private static int Whole(string text, SettingRange range, int fallback, List<string> problems)
    {
        if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value))
        {
            return value;
        }

        problems.Add(range.Problem);
        return fallback;
    }

    // Empty means not entered.
    private static int? Optional(string text, SettingRange range, int? fallback, List<string> problems) =>
        string.IsNullOrWhiteSpace(text) ? null : Whole(text, range, fallback ?? range.Min, problems);

    // The settings as the fields show them.
    private sealed record Draft(
        string PollInterval,
        string RatingVa,
        string RatingW,
        bool Notifications,
        string HistoryDays,
        string MinuteHistoryDays,
        ShutdownMode Mode,
        ShutdownAction Action,
        string OnBatteryMinutes,
        string LowBatteryReadings,
        string CountdownSeconds,
        bool StartWithWindows)
    {
        public static Draft From(AppSettings settings, bool startWithWindows) => new(
            Text(settings.PollInterval.TotalSeconds),
            settings.RatingVa is { } va ? Text(va) : string.Empty,
            settings.RatingW is { } w ? Text(w) : string.Empty,
            settings.Notifications,
            Text(settings.Retention.Samples.TotalDays),
            Text(settings.Retention.Minutes.TotalDays),
            settings.Shutdown.Mode,
            settings.Shutdown.Action,
            Text(settings.Shutdown.OnBatteryFor.TotalMinutes),
            Text(settings.Shutdown.LowBatteryReadings),
            Text(settings.Shutdown.Countdown.TotalSeconds),
            startWithWindows);

        // Each field still as last saved takes the new saved value; an edited one stays.
        public static Draft Merge(Draft edited, Draft saved, Draft fresh) => new(
            Pick(edited.PollInterval, saved.PollInterval, fresh.PollInterval),
            Pick(edited.RatingVa, saved.RatingVa, fresh.RatingVa),
            Pick(edited.RatingW, saved.RatingW, fresh.RatingW),
            Pick(edited.Notifications, saved.Notifications, fresh.Notifications),
            Pick(edited.HistoryDays, saved.HistoryDays, fresh.HistoryDays),
            Pick(edited.MinuteHistoryDays, saved.MinuteHistoryDays, fresh.MinuteHistoryDays),
            Pick(edited.Mode, saved.Mode, fresh.Mode),
            Pick(edited.Action, saved.Action, fresh.Action),
            Pick(edited.OnBatteryMinutes, saved.OnBatteryMinutes, fresh.OnBatteryMinutes),
            Pick(edited.LowBatteryReadings, saved.LowBatteryReadings, fresh.LowBatteryReadings),
            Pick(edited.CountdownSeconds, saved.CountdownSeconds, fresh.CountdownSeconds),
            Pick(edited.StartWithWindows, saved.StartWithWindows, fresh.StartWithWindows));

        private static T Pick<T>(T edited, T saved, T fresh) =>
            EqualityComparer<T>.Default.Equals(edited, saved) ? fresh : edited;

        private static string Text(double value) => value.ToString("0", CultureInfo.CurrentCulture);
    }
}
