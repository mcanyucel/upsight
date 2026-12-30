// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Text.Json;
using Bridgewiz.AppUpdate;
using UPSight.App.Updates;
using UPSight.App.ViewModels;
using UPSight.Core.Monitoring;

namespace UPSight.App.Tests.ViewModels;

public sealed class AboutViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("upsight-tests-").FullName;

    [Fact]
    public void The_first_run_asks_and_saves_nothing_by_itself()
    {
        SettingsStore store = Store();

        AboutViewModel about = Create(store, "1.0.0");

        Assert.True(about.IsFirstRun);
        Assert.True(about.CheckAutomatically);
        Assert.Null(store.Current.CheckForUpdates);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Saves_the_choice_and_does_not_ask_again(bool choice)
    {
        AboutViewModel about = Create(Store(), "1.0.0");
        about.CheckAutomatically = choice;

        Assert.Null(about.Save());

        AboutViewModel next = Create(Store(), "1.0.0"); // from the file
        Assert.False(next.IsFirstRun);
        Assert.Equal(choice, next.CheckAutomatically);
    }

    [Fact]
    public async Task Check_now_finds_a_newer_version()
    {
        AboutViewModel about = Create(Store(), "99.0.0");

        UpdateInfo? update = await about.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new Version(99, 0, 0), update?.Version);
        Assert.Equal("Version 99.0.0 is available.", about.Status);
        Assert.True(about.CanCheck);
    }

    [Fact]
    public async Task Check_now_says_when_there_is_none()
    {
        AboutViewModel about = Create(Store(), "0.0.1");

        Assert.Null(await about.CheckNowAsync(TestContext.Current.CancellationToken));
        Assert.Equal("You have the latest version.", about.Status);
        Assert.Null(about.Error);
    }

    [Fact]
    public async Task Check_now_says_what_went_wrong()
    {
        AboutViewModel about = Create(Store(), latest: null);

        Assert.Null(await about.CheckNowAsync(TestContext.Current.CancellationToken));
        Assert.Null(about.Status);
        Assert.Equal("UPSight is not on the update server yet.", about.Error);
        Assert.True(about.CanCheck);
    }

    [Theory]
    [InlineData(UpsState.OnMains, false, true)]
    [InlineData(UpsState.Unknown, false, true)]
    [InlineData(UpsState.CommLost, false, true)]
    [InlineData(UpsState.OnBattery, false, false)]
    [InlineData(UpsState.LowBattery, false, false)]
    [InlineData(UpsState.OnMains, true, false)]
    public void An_update_waits_for_mains(UpsState state, bool countingDown, bool allowed)
    {
        Assert.Equal(allowed, UpdateGuard.Problem(state, countingDown) is null);
    }

    [Fact]
    public void The_skipped_version_is_saved_with_the_other_settings()
    {
        SettingsStore store = Store();
        store.Save(store.Current with { CheckForUpdates = true, RatingW = 900 });

        new StoredUpdateSettings(store) { SkippedVersion = "2.0.0" }.Save();

        Assert.Equal("2.0.0", Store().Current.SkippedVersion);
        Assert.Equal(900, Store().Current.RatingW);
        Assert.True(Store().Current.CheckForUpdates);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private SettingsStore Store() => new(Path.Combine(_folder, "settings.json"));

    private static AboutViewModel Create(SettingsStore store, string? latest)
    {
        UpdateOptions options = AppInfo.UpdateOptions(new Uri("https://updates.test/"));
        return new AboutViewModel(store, new UpdateClient(new HttpClient(new Server(latest)), options));
    }

    // Answers a check like app-update-server; without a version, as for an app it does not know.
    private sealed class Server(string? latest) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (latest is null)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            using JsonDocument asked = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            string answer = JsonSerializer.Serialize(new
            {
                version = latest,
                downloadUrl = $"/api/update/download/upsight/{latest}",
                releaseNotes = "Notes",
                sha256Hash = new string('a', 64),
                state = UpdateClient.ExpectedState(asked.RootElement.GetProperty("stateSeed").GetInt32()),
            });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, null, "application/json") };
        }
    }
}
