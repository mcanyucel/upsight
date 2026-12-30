// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.History;
using UPSight.Core.Settings;

namespace UPSight.Core.Tests.Settings;

public sealed class SettingsJsonTests
{
    private const string DefaultFile =
        """
        {
          "version": 1,
          "pollIntervalSeconds": 10,
          "upsRatingVa": null,
          "upsRatingW": null,
          "notifications": true,
          "historyDays": 7,
          "minuteHistoryDays": 30,
          "shutdown": {
            "mode": "off",
            "action": "shutdown",
            "onBatteryMinutes": 5,
            "lowBatteryReadings": 5,
            "countdownSeconds": 60
          },
          "checkForUpdates": null,
          "skippedVersion": null
        }

        """;

    [Fact]
    public void Writes_the_defaults_with_a_unit_in_every_name()
    {
        Assert.Equal(DefaultFile.ReplaceLineEndings("\n"), SettingsJson.Write(AppSettings.Default));
    }

    [Fact]
    public void Reads_back_what_it_wrote()
    {
        AppSettings settings = new()
        {
            PollInterval = TimeSpan.FromSeconds(30),
            RatingVa = 1500,
            RatingW = 900,
            Notifications = false,
            Retention = new HistoryRetention(TimeSpan.FromDays(14), TimeSpan.FromDays(365)),
            Shutdown = new ShutdownSettings
            {
                Mode = ShutdownMode.DryRun,
                Action = ShutdownAction.Hibernate,
                OnBatteryFor = TimeSpan.FromMinutes(3),
                LowBatteryReadings = 8,
                Countdown = TimeSpan.FromSeconds(120),
            },
            CheckForUpdates = false,
            SkippedVersion = "0.2.0",
        };

        SettingsReadResult read = SettingsJson.Read(SettingsJson.Write(settings));

        Assert.Equal(settings, read.Settings);
        Assert.Empty(read.Problems);
    }

    [Fact]
    public void Missing_values_take_their_defaults_without_a_problem()
    {
        SettingsReadResult read = SettingsJson.Read("""{ "version": 1, "upsRatingW": 900, "shutdown": { "mode": "on" } }""");

        Assert.Equal(AppSettings.Default with { RatingW = 900, Shutdown = new ShutdownSettings { Mode = ShutdownMode.On } }, read.Settings);
        Assert.Empty(read.Problems);
    }

    [Fact]
    public void Wrong_update_choices_count_as_not_asked()
    {
        SettingsReadResult read = SettingsJson.Read("""{ "checkForUpdates": "yes", "skippedVersion": 2 }""");

        Assert.Equal(AppSettings.Default, read.Settings);
        Assert.Equal(2, read.Problems.Count);
    }

    [Fact]
    public void A_wrong_value_takes_its_default_and_is_reported()
    {
        SettingsReadResult read = SettingsJson.Read(
            """
            {
              "pollIntervalSeconds": 1,
              "historyDays": 2.5,
              "notifications": "yes",
              "upsRatingVa": -3,
              "shutdown": { "countdownSeconds": "60", "lowBatteryReadings": 1 }
            }
            """);

        Assert.Equal(AppSettings.Default, read.Settings);
        Assert.Equal(
            [
                "upsRatingVa: expected a whole number from 1 to 100000 or null (got -3); leaving it empty",
                "pollIntervalSeconds: expected a whole number from 2 to 60 (got 1); using 10",
                "notifications: expected true or false (got \"yes\"); using true",
                "historyDays: expected a whole number from 1 to 90 (got 2.5); using 7",
                "shutdown.lowBatteryReadings: expected a whole number from 2 to 60 (got 1); using 5",
                "shutdown.countdownSeconds: expected a whole number from 15 to 600 (got \"60\"); using 60",
            ],
            read.Problems);
    }

    [Theory]
    [InlineData("\"always\"")]
    [InlineData("2")] // matched by name only
    [InlineData("true")]
    public void An_unknown_shutdown_mode_means_off(string mode)
    {
        SettingsReadResult read = SettingsJson.Read($$"""{ "shutdown": { "mode": {{mode}}, "action": "hibernate" } }""");

        Assert.Equal(ShutdownMode.Off, read.Settings.Shutdown.Mode);
        Assert.Equal(ShutdownAction.Hibernate, read.Settings.Shutdown.Action);
        Assert.Equal($"shutdown.mode: expected one of \"off\", \"dryRun\", \"on\" (got {mode}); using \"off\"", Assert.Single(read.Problems));
    }

    [Fact]
    public void Names_are_matched_whatever_the_case()
    {
        Assert.Equal(ShutdownMode.DryRun, SettingsJson.Read("""{ "shutdown": { "mode": "DRYRUN" } }""").Settings.Shutdown.Mode);
    }

    [Fact]
    public void More_watts_than_va_leaves_the_rating_empty()
    {
        SettingsReadResult read = SettingsJson.Read("""{ "upsRatingVa": 900, "upsRatingW": 1500 }""");

        Assert.Null(read.Settings.RatingVa);
        Assert.Null(read.Settings.RatingW);
        Assert.Single(read.Problems);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"pollIntervalSeconds\": ")]
    [InlineData("[]")]
    public void A_broken_file_gives_the_defaults(string json)
    {
        SettingsReadResult read = SettingsJson.Read(json);

        Assert.Equal(AppSettings.Default, read.Settings);
        Assert.EndsWith("using the defaults", Assert.Single(read.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void Ignores_comments_and_fields_it_does_not_know()
    {
        SettingsReadResult read = SettingsJson.Read(
            """
            {
              // from a newer version
              "version": 2,
              "nightHours": { "from": "00:00" },
              "pollIntervalSeconds": 20,
            }
            """);

        Assert.Equal(TimeSpan.FromSeconds(20), read.Settings.PollInterval);
        Assert.Empty(read.Problems);
    }

    [Fact]
    public void Validate_names_each_wrong_value()
    {
        AppSettings settings = AppSettings.Default with
        {
            PollInterval = TimeSpan.FromSeconds(2.5),
            RatingVa = 600,
            RatingW = 900,
            Shutdown = new ShutdownSettings { Countdown = TimeSpan.FromSeconds(5) },
        };

        IReadOnlyList<string> problems = settings.Validate();

        Assert.Equal(3, problems.Count);
        Assert.StartsWith("Poll interval:", problems[0], StringComparison.Ordinal);
        Assert.StartsWith("UPS rating:", problems[1], StringComparison.Ordinal);
        Assert.StartsWith("Countdown:", problems[2], StringComparison.Ordinal);
        Assert.Empty(AppSettings.Default.Validate());
        Assert.Throws<ArgumentException>(() => SettingsJson.Write(settings));
    }
}
