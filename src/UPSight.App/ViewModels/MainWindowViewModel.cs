// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using UPSight.App.Startup;
using UPSight.Core.Abstractions;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Core.Rules;

namespace UPSight.App.ViewModels;

/// <summary>The main window: the UPS state and its latest values, for the dashboard and details tabs.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private const string NoValue = "-";

    private readonly IUpsSource _source;
    private readonly INotifier _notifier;
    private readonly IHistoryStore _history;
    private readonly SettingsStore _settings;
    private readonly TimeProvider _time;
    private double? _nominalBatteryVoltage; // from the F reply, for the battery level
    private int? _loadPercent; // the last load, for the load in W

    public MainWindowViewModel(
        IUpsSource source,
        INotifier notifier,
        IHistoryStore history,
        SettingsStore settings,
        IShutdownService shutdown,
        IStartupRegistration startup,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(shutdown);
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(time);
        _source = source;
        _notifier = notifier;
        _history = history;
        _settings = settings;
        _time = time;
        Title = source.IsSimulated ? "UPSight (simulated UPS)" : "UPSight";
        History = new HistoryViewModel(history, time, () => settings.Current.PollInterval);
        Shutdown = new ShutdownViewModel(shutdown, notifier, settings, time, source.IsSimulated);
        Settings = new SettingsViewModel(settings, startup, time, shutdown.CanHibernate, source.IsSimulated);
        NotificationsPaused = !settings.Current.Notifications;
        SettingsProblem = settings.Problem;
        ShowRating();
        settings.Changed += OnSettingsChanged;
    }

    public string Title { get; }

    /// <summary>The History tab.</summary>
    public HistoryViewModel History { get; }

    /// <summary>The shutdown rule and its countdown.</summary>
    public ShutdownViewModel Shutdown { get; }

    /// <summary>The Settings tab.</summary>
    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial UpsState State { get; private set; } = UpsState.Unknown;

    public string StateText => State switch
    {
        UpsState.Unknown => "Connecting...",
        UpsState.OnMains => "On mains",
        UpsState.OnBattery => "On battery",
        UpsState.LowBattery => "Battery low",
        UpsState.Fault => "UPS fault",
        UpsState.CommLost => "UPS not answering",
        _ => State.ToString(),
    };

    /// <summary>When true, state changes show no notification. Saved in the settings.</summary>
    [ObservableProperty]
    public partial bool NotificationsPaused { get; set; }

    /// <summary>What is wrong with the settings file, or why it was not saved. Null when all is well.</summary>
    [ObservableProperty]
    public partial string? SettingsProblem { get; private set; }

    /// <summary>When the current state began, in local time, such as "since 14:03:27".</summary>
    [ObservableProperty]
    public partial string StateSince { get; private set; } = string.Empty;

    /// <summary>Why there is no UPS, or the last reading's error. Null when all is well.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    /// <summary>Why the readings are not being saved. Null when all is well.</summary>
    [ObservableProperty]
    public partial string? HistoryProblem { get; private set; }

    [ObservableProperty]
    public partial string Input { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Output { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Load { get; private set; } = NoValue;

    /// <summary>The load in W, such as "about 108 W", from the rating in the settings. Null without one.</summary>
    [ObservableProperty]
    public partial string? LoadWatts { get; private set; }

    /// <summary>The UPS rating from the settings, such as "1500 VA / 900 W".</summary>
    [ObservableProperty]
    public partial string Rating { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Frequency { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Battery { get; private set; } = NoValue;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BatteryLevelText))]
    public partial BatteryLevel BatteryLevel { get; private set; } = BatteryLevel.Unknown;

    /// <summary>Full, OK or Low. On mains "OK" means the battery is recharging.</summary>
    public string BatteryLevelText => BatteryLevel switch
    {
        BatteryLevel.Full => "Full",
        BatteryLevel.Ok when State == UpsState.OnMains => "OK, charging",
        BatteryLevel.Ok => "OK",
        BatteryLevel.Low => "Low",
        _ => NoValue,
    };

    [ObservableProperty]
    public partial string Temperature { get; private set; } = NoValue;

    /// <summary>The local time of the last good reading.</summary>
    [ObservableProperty]
    public partial string Updated { get; private set; } = NoValue;

    /// <summary>The device name, or its path if it has none.</summary>
    [ObservableProperty]
    public partial string Device { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string DevicePath { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Firmware { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string NominalBattery { get; private set; } = NoValue;

    /// <summary>The last reply as received, with the carriage return shown as \r.</summary>
    [ObservableProperty]
    public partial string RawReply { get; private set; } = NoValue;

    /// <summary>The last status flags, as bits (b7 first) and by name.</summary>
    [ObservableProperty]
    public partial string Flags { get; private set; } = NoValue;

    /// <summary>
    /// Opens the UPS and follows it until <paramref name="cancellationToken"/> is cancelled. Never
    /// throws: problems end up in <see cref="Message"/>. Start it on the UI thread; it stays there.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _ = History.LoadAsync(); // never throws; the history shows even without a UPS

        try
        {
            UpsOpenResult opened = _source.OpenFirst();
            if (opened.Ups is not { } ups)
            {
                Message = opened.Problem;
                return;
            }

            await using (ups)
            {
                Device = ups.Device.Product ?? ups.Device.Path;
                DevicePath = ups.Device.Path;
                await ReadDetailsAsync(ups, cancellationToken);
                Shutdown.Begin(_nominalBatteryVoltage);

                // Made here, not by the container: it needs the transport, which exists only now.
                // The interval is read after each reading, so a new one in the settings applies at once.
                UpsMonitor monitor = new(ups, sample => PollSchedule.After(sample, _settings.Current.PollInterval), _time);
                HistoryRecorder recorder = new(_history, _settings.Current.Retention);
                try
                {
                    await foreach (UpsSample sample in monitor.ReadAllAsync(cancellationToken))
                    {
                        Apply(sample);
                        Shutdown.Observe(sample);
                        History.Add(sample);
                        recorder.Retention = _settings.Current.Retention;
                        // Not cancelled with the loop: a write cut short would drop the queued readings.
                        await SaveHistoryAsync(() => recorder.AddAsync(sample, CancellationToken.None));
                    }
                }
                finally
                {
                    // Also when the app quits: the last readings still go to disk.
                    await SaveHistoryAsync(() => recorder.FlushAsync(CancellationToken.None));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
        catch (Exception ex)
        {
            // The loop runs unobserved ("fire and forget"), so nothing may escape it.
            Message = $"Monitoring stopped: {ex.Message}";
        }
    }

    // Updates the properties from one reading. A failed reading keeps the last values.
    internal void Apply(UpsSample sample)
    {
        State = sample.State;
        Message = sample.Error;
        if (sample.Change is { } change)
        {
            StateSince = $"since {LocalTime(sample.At)}";
            Notify(change);
        }

        if (sample.Raw is { } raw)
        {
            RawReply = raw.Replace("\r", "\\r", StringComparison.Ordinal);
        }

        if (sample.Status is not { } status)
        {
            return;
        }

        Input = Number(status.InputVoltage, "0.0", "V");
        Output = Number(status.OutputVoltage, "0.0", "V");
        Load = Number(status.LoadPercent, "0", "%");
        _loadPercent = status.LoadPercent;
        ShowLoadWatts();
        Frequency = Number(status.InputFrequency, "0.0", "Hz");
        Battery = Number(status.BatteryVoltage, "0.0", "V");
        Temperature = Number(status.Temperature, "0.0", "°C");
        BatteryLevel = BatteryGauge.Estimate(status, _nominalBatteryVoltage);
        OnPropertyChanged(nameof(BatteryLevelText)); // it also depends on State
        Flags = $"{Convert.ToString((byte)status.Flags, 2).PadLeft(8, '0')}  ({status.Flags})";
        Updated = LocalTime(sample.At);
    }

    partial void OnNotificationsPausedChanged(bool value)
    {
        if (value == !_settings.Current.Notifications)
        {
            return; // saved so already (or just loaded)
        }

        try
        {
            _settings.Save(_settings.Current with { Notifications = !value });
            SettingsProblem = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The pause still holds until the app quits.
            SettingsProblem = $"Settings not saved: {ex.Message}";
        }
    }

    // A save from the Settings tab (or the tray's pause) takes effect here at once.
    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        NotificationsPaused = !_settings.Current.Notifications;
        SettingsProblem = _settings.Problem;
        ShowRating();
    }

    private void ShowRating()
    {
        (int? va, int? w) = (_settings.Current.RatingVa, _settings.Current.RatingW);
        Rating = (va, w) switch
        {
            ({ } both, { } watts) => string.Create(CultureInfo.CurrentCulture, $"{both} VA / {watts} W"),
            ({ } only, null) => string.Create(CultureInfo.CurrentCulture, $"{only} VA"),
            (null, { } only) => string.Create(CultureInfo.CurrentCulture, $"{only} W"),
            _ => "Not entered (Settings tab)",
        };
        ShowLoadWatts();
    }

    // The UPS reports only a percentage of its rated power.
    private void ShowLoadWatts() =>
        LoadWatts = (_loadPercent, _settings.Current.RatingW) is ({ } percent, { } watts)
            ? string.Create(CultureInfo.CurrentCulture, $"about {Math.Round(percent * watts / 100.0, MidpointRounding.AwayFromZero):0} W")
            : null;

    // A history that cannot be written must never stop the monitoring. The problem stays shown
    // until a batch is written again.
    private async Task SaveHistoryAsync(Func<Task<bool>> write)
    {
        try
        {
            if (await write())
            {
                HistoryProblem = null;
            }
        }
        catch (Exception ex)
        {
            HistoryProblem = $"History not saved: {ex.Message}";
        }
    }

    private void Notify(UpsStateChange change)
    {
        if (NotificationsPaused || NotificationRules.For(change) is not { } notification)
        {
            return;
        }

        // A simulated power cut must never be mistaken for a real one.
        _notifier.Notify(_source.IsSimulated ? notification with { Title = $"Simulated: {notification.Title}" } : notification);
    }

    // Firmware and nominal battery voltage, read once. Optional: a UPS that does not answer here
    // is reported by the status loop right after.
    private async Task ReadDetailsAsync(IUpsTransport ups, CancellationToken cancellationToken)
    {
        if (InfoParser.TryParse(await TryQueryAsync(ups, UpsQuery.Info, cancellationToken), out UpsInfo? info))
        {
            Firmware = info.FirmwareVersion ?? NoValue;
        }

        if (RatingParser.TryParse(await TryQueryAsync(ups, UpsQuery.Rating, cancellationToken), out UpsRating? rating))
        {
            ApplyRating(rating);
        }
    }

    // The nominal battery voltage turns the battery voltage into a level.
    internal void ApplyRating(UpsRating rating)
    {
        _nominalBatteryVoltage = rating.NominalBatteryVoltage;
        NominalBattery = Number(rating.NominalBatteryVoltage, "0.0", "V");
    }

    private static async Task<string?> TryQueryAsync(IUpsTransport ups, UpsQuery query, CancellationToken cancellationToken)
    {
        try
        {
            return await ups.QueryAsync(query, cancellationToken);
        }
        catch (UpsTransportException)
        {
            return null;
        }
    }

    private static string LocalTime(DateTimeOffset at) => at.ToLocalTime().ToString("T", CultureInfo.CurrentCulture);

    // The UI follows the user's language (a decimal comma in Turkish), unlike the CLI's logs.
    private static string Number(double? value, string format, string unit) =>
        value is { } number ? $"{number.ToString(format, CultureInfo.CurrentCulture)} {unit}" : NoValue;

    private static string Number(int? value, string format, string unit) =>
        value is { } number ? $"{number.ToString(format, CultureInfo.CurrentCulture)} {unit}" : NoValue;
}
