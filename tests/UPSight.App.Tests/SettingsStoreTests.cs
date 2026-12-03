// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Settings;

namespace UPSight.App.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("upsight-tests-").FullName;

    private string FilePath => Path.Combine(_folder, "sub", "settings.json");

    [Fact]
    public void Starts_with_the_defaults_when_there_is_no_file()
    {
        SettingsStore store = new(FilePath);

        Assert.Equal(AppSettings.Default, store.Current);
        Assert.Null(store.Problem);
        Assert.False(File.Exists(FilePath)); // written on the first save only
    }

    [Fact]
    public void Saves_for_the_next_start_and_says_when_they_changed()
    {
        SettingsStore store = new(FilePath);
        int changes = 0;
        store.Changed += (_, _) => changes++;
        AppSettings settings = AppSettings.Default with { RatingVa = 1500, RatingW = 900 };

        store.Save(settings);
        store.Save(settings);

        Assert.Equal(1, changes);
        Assert.Equal(settings, new SettingsStore(FilePath).Current);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Refuses_settings_that_are_not_valid()
    {
        SettingsStore store = new(FilePath);

        Assert.Throws<ArgumentException>(() => store.Save(AppSettings.Default with { PollInterval = TimeSpan.FromSeconds(1) }));

        Assert.Equal(AppSettings.Default, store.Current);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Reports_a_broken_file_until_the_next_save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ \"pollIntervalSeconds\": 1, \"shutdown\": { \"mode\": \"maybe\" } }");

        SettingsStore store = new(FilePath);

        Assert.Equal(AppSettings.Default, store.Current);
        Assert.StartsWith("Some settings in settings.json were wrong and use their defaults: pollIntervalSeconds:", store.Problem, StringComparison.Ordinal);
        Assert.Contains("shutdown.mode", store.Problem, StringComparison.Ordinal);

        store.Save(store.Current);

        Assert.Null(store.Problem);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
