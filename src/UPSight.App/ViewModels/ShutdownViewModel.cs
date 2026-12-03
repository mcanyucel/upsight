// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Rules;
using UPSight.Core.Settings;

namespace UPSight.App.ViewModels;

/// <summary>
/// Runs the <see cref="ShutdownRule"/> on the readings and carries out what it says: the countdown
/// (shown by the countdown window), its toasts, and the shutdown itself. Use it on the UI thread only.
/// </summary>
/// <remarks>
/// It never turns off the computer for a simulated UPS, whatever the settings say: then
/// <see cref="ShutdownMode.On"/> behaves like a dry run. The shutdown toasts show even while
/// notifications are paused.
/// </remarks>
public sealed partial class ShutdownViewModel : ObservableObject
{
    private readonly IShutdownService _service;
    private readonly INotifier _notifier;
    private readonly SettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly bool _simulated;
    private ShutdownRule _rule = new(nominalBatteryVoltage: null);

    /// <param name="simulatedUps">True with the simulated UPS: never turn the computer off.</param>
    public ShutdownViewModel(IShutdownService service, INotifier notifier, SettingsStore settings, TimeProvider time, bool simulatedUps)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(time);
        _service = service;
        _notifier = notifier;
        _settings = settings;
        _time = time;
        _simulated = simulatedUps || service.IsSimulated;
    }

    /// <summary>True while a countdown runs: the countdown window is shown.</summary>
    [ObservableProperty]
    public partial bool IsCountingDown { get; private set; }

    /// <summary>The countdown, such as "Shutting down in 42 s".</summary>
    [ObservableProperty]
    public partial string Headline { get; private set; } = string.Empty;

    /// <summary>Why the countdown runs, such as "The UPS has been on battery for 5 min.".</summary>
    [ObservableProperty]
    public partial string Reason { get; private set; } = string.Empty;

    /// <summary>True when the countdown will not turn the computer off: a dry run, or a simulated UPS.</summary>
    [ObservableProperty]
    public partial bool IsDryRun { get; private set; }

    /// <summary>What the dry-run countdown will do instead, such as "Dry run: the computer will not be turned off.".</summary>
    [ObservableProperty]
    public partial string DryRunNote { get; private set; } = string.Empty;

    /// <summary>What happened last, such as "Countdown cancelled at 14:20:05.". Null before anything happened.</summary>
    [ObservableProperty]
    public partial string? Status { get; private set; }

    private ShutdownSettings Settings => _settings.Current.Shutdown;

    /// <summary>Starts again for a newly opened UPS, whose nominal battery voltage the gauge needs.</summary>
    public void Begin(double? nominalBatteryVoltage)
    {
        _rule = new ShutdownRule(nominalBatteryVoltage);
        IsCountingDown = false;
    }

    /// <summary>Takes a reading.</summary>
    public void Observe(UpsSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        Handle(_rule.Observe(sample, Settings));
    }

    /// <summary>Updates the countdown and ends it when due. Call it about once a second while counting down.</summary>
    public void Tick()
    {
        Handle(_rule.Tick(_time.GetUtcNow(), Settings));
        UpdateHeadline();
    }

    /// <summary>The user cancels the countdown.</summary>
    public void Cancel() => Handle(_rule.Cancel());

    private void Handle(ShutdownEvent? shutdownEvent)
    {
        switch (shutdownEvent)
        {
            case CountdownStarted started:
                IsDryRun = _simulated || Settings.Mode == ShutdownMode.DryRun;
                DryRunNote = _simulated
                    ? "Simulated UPS: the computer will not be turned off."
                    : "Dry run: the computer will not be turned off.";
                Reason = started.Countdown.Reason == ShutdownReason.LowBattery
                    ? "The UPS battery is low."
                    : string.Create(CultureInfo.CurrentCulture, $"The UPS has been on battery for {Settings.OnBatteryFor.TotalMinutes:0} min.");
                UpdateHeadline();
                IsCountingDown = true;
                Toast(
                    Headline,
                    IsDryRun ? $"{Reason} {DryRunNote}" : $"{Reason} Save your work, or cancel in UPSight.");
                break;

            case CountdownStopped stopped:
                IsCountingDown = false;
                Status = stopped.Why switch
                {
                    CountdownStop.PowerBack => $"Countdown stopped at {Now()}: power is back.",
                    CountdownStop.Cancelled => $"Countdown cancelled at {Now()}.",
                    CountdownStop.CommLost => $"Countdown stopped at {Now()}: the UPS is not answering, so UPSight cannot tell whether the power is still out.",
                    _ => $"Countdown stopped at {Now()}: the shutdown rule was turned off.",
                };
                break;

            case ShutdownDue due:
                IsCountingDown = false;
                if (_simulated || due.Mode != ShutdownMode.On)
                {
                    Status = $"{(_simulated ? "Simulated" : "Dry run")} at {Now()}: the computer would {ActionWord(capital: false)} now.";
                    Toast($"{(_simulated ? "Simulated" : "Dry run")}: the computer would {ActionWord(capital: false)} now", Reason);
                }
                else
                {
                    _ = TurnOffAsync(Settings.Action);
                }

                break;
        }
    }

    // Never throws: a refusal is shown, and the monitoring goes on.
    private async Task TurnOffAsync(ShutdownAction action)
    {
        Status = $"{ActionWord(capital: true)} at {Now()}...";
        try
        {
            ShutdownAction done = await _service.TurnOffAsync(action);
            Status = done == ShutdownAction.Hibernate
                ? $"Woke up from hibernation at {Now()}."
                : action == ShutdownAction.Hibernate
                    ? $"Hibernation failed, so Windows is shutting down ({Now()})."
                    : $"Windows is shutting down ({Now()}).";
        }
        catch (Exception ex)
        {
            Status = $"Shutdown failed: {ex.Message}";
            Toast("Shutdown failed", $"{ex.Message} Save your work and shut down by hand.");
        }
    }

    private void UpdateHeadline()
    {
        if (_rule.Countdown is { } countdown)
        {
            string countdownText = $"{ActionWord(capital: true)} in {Seconds(countdown.EndsAt)} s";
            Headline = !IsDryRun
                ? countdownText
                : $"{(_simulated ? "Simulated" : "Dry run")}: {char.ToLowerInvariant(countdownText[0])}{countdownText[1..]}";
        }
    }

    private int Seconds(DateTimeOffset endsAt) => (int)Math.Max(0, Math.Ceiling((endsAt - _time.GetUtcNow()).TotalSeconds));

    private string ActionWord(bool capital) => (Settings.Action, capital) switch
    {
        (ShutdownAction.Hibernate, true) => "Hibernating",
        (ShutdownAction.Hibernate, false) => "hibernate",
        (_, true) => "Shutting down",
        _ => "shut down",
    };

    private void Toast(string title, string body) => _notifier.Notify(new UpsNotification(title, body));

    private string Now() => _time.GetLocalNow().ToString("T", CultureInfo.CurrentCulture);
}
