// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Data.Sqlite;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.Storage.Sqlite.Tests;

public sealed class SqliteHistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("upsight-tests-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string DatabasePath => Path.Combine(_folder, "history.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Reads_back_what_it_stored()
    {
        using SqliteHistoryStore store = new(DatabasePath);

        await store.AppendAsync([OnMains(0, 228.0, load: 13), Failed(2)], Ct);
        IReadOnlyList<HistorySample> samples = await store.ReadSamplesAsync(T0, T0.AddMinutes(1), Ct);

        Assert.Equal(2, samples.Count);
        Assert.Equal(
            new HistorySample(T0, UpsState.OnMains, 228.0, 0.0, 227.0, 13, 50.0, 27.1, 29.0, UpsStatusFlags.StandbyType),
            samples[0]);
        Assert.Equal(new HistorySample(T0.AddSeconds(2), UpsState.CommLost, null, null, null, null, null, null, null, null), samples[1]);
    }

    [Fact]
    public async Task Ranges_include_from_and_exclude_to()
    {
        using SqliteHistoryStore store = new(DatabasePath);
        await store.AppendAsync([OnMains(0, 228), OnMains(2, 228), OnMains(4, 228)], Ct);

        IReadOnlyList<HistorySample> samples = await store.ReadSamplesAsync(T0.AddSeconds(2), T0.AddSeconds(4), Ct);

        Assert.Equal([T0.AddSeconds(2)], samples.Select(sample => sample.At));
    }

    [Fact]
    public async Task Summarizes_each_minute()
    {
        using SqliteHistoryStore store = new(DatabasePath);

        await store.AppendAsync([OnMains(0, 220, load: 10), OnMains(30, 230, load: 20), OnMains(60, 225, load: 15)], Ct);
        IReadOnlyList<MinuteSummary> minutes = await store.ReadMinutesAsync(T0, T0.AddHours(1), Ct);

        Assert.Equal([T0, T0.AddMinutes(1)], minutes.Select(minute => minute.Start));
        Assert.Equal(2, minutes[0].Count);
        Assert.Equal(new ValueSummary(220, 225, 230), minutes[0].InputVoltage);
        Assert.Equal(new ValueSummary(10, 15, 20), minutes[0].LoadPercent);
        Assert.Equal(new ValueSummary(225, 225, 225), minutes[1].InputVoltage);
    }

    [Fact]
    public async Task A_minute_written_in_two_batches_is_summarized_whole()
    {
        using SqliteHistoryStore store = new(DatabasePath);

        await store.AppendAsync([OnMains(0, 220)], Ct);
        await store.AppendAsync([OnMains(10, 230)], Ct);
        MinuteSummary minute = Assert.Single(await store.ReadMinutesAsync(T0, T0.AddHours(1), Ct));

        Assert.Equal(2, minute.Count);
        Assert.Equal(new ValueSummary(220, 225, 230), minute.InputVoltage);
    }

    [Fact]
    public async Task A_minute_of_failed_readings_has_a_count_but_no_values()
    {
        using SqliteHistoryStore store = new(DatabasePath);

        await store.AppendAsync([Failed(0), Failed(2)], Ct);
        MinuteSummary minute = Assert.Single(await store.ReadMinutesAsync(T0, T0.AddHours(1), Ct));

        Assert.Equal(2, minute.Count);
        Assert.Null(minute.InputVoltage);
        Assert.Null(minute.Temperature);
    }

    [Fact]
    public async Task Stores_state_changes_and_reads_the_one_before_the_range()
    {
        using SqliteHistoryStore store = new(DatabasePath);
        await store.AppendAsync(
            [
                OnMains(0, 228, new UpsStateChange(UpsState.Unknown, UpsState.OnMains)),
                OnBattery(60, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)),
                OnMains(120, 228, new UpsStateChange(UpsState.OnBattery, UpsState.OnMains)),
                OnMains(122, 228),
            ],
            Ct);

        IReadOnlyList<HistoryEvent> events = await store.ReadEventsAsync(T0.AddSeconds(90), T0.AddHours(1), Ct);

        Assert.Equal(
            [
                new HistoryEvent(T0.AddSeconds(60), UpsState.OnMains, UpsState.OnBattery),
                new HistoryEvent(T0.AddSeconds(120), UpsState.OnBattery, UpsState.OnMains),
            ],
            events);
    }

    [Fact]
    public async Task Pruning_drops_old_readings_and_summaries_but_keeps_state_changes()
    {
        using SqliteHistoryStore store = new(DatabasePath);
        await store.AppendAsync(
            [
                OnMains(0, 228, new UpsStateChange(UpsState.Unknown, UpsState.OnMains)),
                OnMains(3600, 228),
                OnMains(7200, 228),
            ],
            Ct);

        // Readings older than 1 h and summaries older than 2 h, as seen at T0 + 2 h.
        await store.PruneAsync(T0.AddHours(2), new HistoryRetention(TimeSpan.FromHours(1), TimeSpan.FromHours(2)), Ct);

        DateTimeOffset end = T0.AddDays(1);
        Assert.Equal([T0.AddHours(1), T0.AddHours(2)], (await store.ReadSamplesAsync(T0, end, Ct)).Select(sample => sample.At));
        Assert.Equal(3, (await store.ReadMinutesAsync(T0, end, Ct)).Count);
        Assert.Single(await store.ReadEventsAsync(T0, end, Ct));
    }

    [Fact]
    public async Task Keeps_the_history_when_reopened()
    {
        using (SqliteHistoryStore store = new(DatabasePath))
        {
            await store.AppendAsync([OnMains(0, 228)], Ct);
        }

        using SqliteHistoryStore reopened = new(DatabasePath);

        Assert.Single(await reopened.ReadSamplesAsync(T0, T0.AddMinutes(1), Ct));
    }

    [Fact]
    public void Refuses_a_file_from_a_newer_version()
    {
        using (SqliteConnection connection = new($"Data Source={DatabasePath};Pooling=False"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"PRAGMA user_version = {SqliteHistoryStore.SchemaVersion + 1}";
            command.ExecuteNonQuery();
        }

        Assert.Throws<NotSupportedException>(() => new SqliteHistoryStore(DatabasePath));
    }

    [Fact]
    public async Task Refuses_work_after_dispose()
    {
        SqliteHistoryStore store = new(DatabasePath);
        store.Dispose();
        store.Dispose(); // twice is fine

        await Assert.ThrowsAsync<ObjectDisposedException>(() => store.ReadSamplesAsync(T0, T0.AddMinutes(1), Ct));
    }

    private static UpsSample OnMains(int second, double input, UpsStateChange? change = null, int load = 13) =>
        Reading(second, UpsState.OnMains, new UpsStatus(input, 0.0, 227.0, load, 50.0, 27.1, 29.0, UpsStatusFlags.StandbyType, "raw"), change);

    private static UpsSample OnBattery(int second, UpsStateChange? change = null) =>
        Reading(second, UpsState.OnBattery, new UpsStatus(0.0, 0.0, 220.0, 20, 0.0, 25.0, 29.0, UpsStatusFlags.UtilityFail | UpsStatusFlags.StandbyType, "raw"), change);

    private static UpsSample Failed(int second) =>
        new(T0.AddSeconds(second), Status: null, Raw: null, Error: "no answer", UpsState.CommLost, Change: null);

    private static UpsSample Reading(int second, UpsState state, UpsStatus status, UpsStateChange? change) =>
        new(T0.AddSeconds(second), status, status.Raw, Error: null, state, change);
}
