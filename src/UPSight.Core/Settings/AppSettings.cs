// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Core.History;

namespace UPSight.Core.Settings;

/// <summary>What the shutdown rule does when it fires.</summary>
public enum ShutdownMode
{
    /// <summary>Nothing: the rule does not run. The default (docs/SAFETY.md: shutdown is opt-in).</summary>
    Off,

    /// <summary>Shows the countdown and notifies, but never shuts the computer down.</summary>
    DryRun,

    /// <summary>Shuts the computer down when the countdown ends.</summary>
    On,
}

/// <summary>How the computer is turned off.</summary>
public enum ShutdownAction
{
    Shutdown,

    /// <summary>Keeps the open work. Needs hibernation enabled in Windows.</summary>
    Hibernate,
}

/// <summary>The shutdown rule: on battery too long, or the battery low for several readings in a row.</summary>
public sealed record ShutdownSettings
{
    public ShutdownMode Mode { get; init; } = ShutdownMode.Off;

    public ShutdownAction Action { get; init; } = ShutdownAction.Shutdown;

    /// <summary>The countdown starts after this long on battery.</summary>
    public TimeSpan OnBatteryFor { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The countdown starts when this many readings in a row say the battery is low.</summary>
    public int LowBatteryReadings { get; init; } = 5;

    /// <summary>The time the user has to cancel.</summary>
    public TimeSpan Countdown { get; init; } = TimeSpan.FromSeconds(60);
}

/// <summary>
/// The user's settings. Any value can be held; <see cref="Validate"/> checks them against
/// <see cref="SettingLimits"/>. Saved as JSON by <see cref="SettingsJson"/>.
/// </summary>
public sealed record AppSettings
{
    public static AppSettings Default { get; } = new();

    /// <summary>The time between readings on mains. Off mains the app always reads every 2 s.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The UPS rating in VA, as printed on it. Null until the user enters it.</summary>
    public int? RatingVa { get; init; }

    /// <summary>The UPS rating in W, which turns the load % into watts. Null until the user enters it.</summary>
    public int? RatingW { get; init; }

    /// <summary>Toasts on state changes ("Pause notifications" in the tray menu turns them off).</summary>
    public bool Notifications { get; init; } = true;

    public HistoryRetention Retention { get; init; } = HistoryRetention.Default;

    public ShutdownSettings Shutdown { get; init; } = new();

    /// <summary>Look for a new version at startup. Null: the user has not been asked yet, so do not check.</summary>
    public bool? CheckForUpdates { get; init; }

    /// <summary>The version the user chose to skip, such as "0.2.0"; the startup check does not offer it.</summary>
    public string? SkippedVersion { get; init; }

    /// <summary>What is wrong with these settings, one line per value. Empty when they can be saved.</summary>
    public IReadOnlyList<string> Validate()
    {
        List<string> problems = [];
        Check(problems, SettingLimits.PollIntervalSeconds, PollInterval.TotalSeconds);
        Check(problems, SettingLimits.RatingVa, RatingVa);
        Check(problems, SettingLimits.RatingW, RatingW);
        if (RatingVa is { } va && RatingW is { } w && w > va)
        {
            problems.Add("UPS rating: the watts cannot be more than the VA.");
        }

        Check(problems, SettingLimits.HistoryDays, Retention.Samples.TotalDays);
        Check(problems, SettingLimits.MinuteHistoryDays, Retention.Minutes.TotalDays);
        Check(problems, SettingLimits.OnBatteryMinutes, Shutdown.OnBatteryFor.TotalMinutes);
        Check(problems, SettingLimits.LowBatteryReadings, Shutdown.LowBatteryReadings);
        Check(problems, SettingLimits.CountdownSeconds, Shutdown.Countdown.TotalSeconds);
        if (!Enum.IsDefined(Shutdown.Mode))
        {
            problems.Add("Shutdown mode: unknown value.");
        }

        if (!Enum.IsDefined(Shutdown.Action))
        {
            problems.Add("Shutdown action: unknown value.");
        }

        return problems;
    }

    private static void Check(List<string> problems, SettingRange range, double? value)
    {
        if (value is { } number && !range.Contains(number))
        {
            problems.Add(range.Problem);
        }
    }
}

/// <summary>The whole numbers a setting may take, in the unit it is entered and saved in.</summary>
/// <param name="Name">The setting as the settings screen names it, such as "Poll interval".</param>
public readonly record struct SettingRange(string Name, int Min, int Max, string Unit)
{
    public bool Contains(double value) => value >= Min && value <= Max && value == Math.Floor(value);

    /// <summary>What to say about a value out of range, such as "Poll interval: must be a whole number from 2 to 60 s.".</summary>
    public string Problem => string.Create(CultureInfo.CurrentCulture, $"{Name}: must be a whole number from {Min} to {Max} {Unit}.");
}

/// <summary>The limits of the settings, shared by the settings file and the settings screen.</summary>
public static class SettingLimits
{
    /// <summary>The chip refreshes only every 3 to 4 s; faster gains nothing (docs/SAFETY.md).</summary>
    public static readonly SettingRange PollIntervalSeconds = new("Poll interval", 2, 60, "s");

    public static readonly SettingRange RatingVa = new("UPS rating (VA)", 1, 100_000, "VA");

    public static readonly SettingRange RatingW = new("UPS rating (W)", 1, 100_000, "W");

    /// <summary>The CSV export and the 24 h chart read raw readings, so a day is the least.</summary>
    public static readonly SettingRange HistoryDays = new("Raw history", 1, 90, "days");

    /// <summary>The 7 d chart reads the per-minute summaries, so a week is the least.</summary>
    public static readonly SettingRange MinuteHistoryDays = new("Per-minute history", 7, 3650, "days");

    public static readonly SettingRange OnBatteryMinutes = new("On battery for", 1, 120, "min");

    /// <summary>Never a single reading (docs/SAFETY.md).</summary>
    public static readonly SettingRange LowBatteryReadings = new("Low battery readings", 2, 60, "readings");

    public static readonly SettingRange CountdownSeconds = new("Countdown", 15, 600, "s");
}
