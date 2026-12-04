// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.History;
using UPSight.Core.Monitoring;

namespace UPSight.Core.Tests.History;

public sealed class HistoryRecorderTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Holds_readings_until_the_oldest_is_ten_seconds_old()
    {
        FakeStore store = new();
        HistoryRecorder recorder = new(store);

        for (int second = 0; second < 10; second += 2)
        {
            Assert.False(await recorder.AddAsync(Reading(second), Ct));
        }

        Assert.Empty(store.Batches);
        Assert.Equal(5, recorder.PendingCount);

        Assert.True(await recorder.AddAsync(Reading(10), Ct));

        Assert.Equal([6], store.Batches.Select(batch => batch.Length));
        Assert.Equal(0, recorder.PendingCount);
    }

    [Fact]
    public async Task Writes_at_once_when_the_state_changes()
    {
        FakeStore store = new();
        HistoryRecorder recorder = new(store);

        await recorder.AddAsync(Reading(0), Ct);
        await recorder.AddAsync(Reading(2, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)), Ct);

        UpsSample[] batch = Assert.Single(store.Batches);
        Assert.Equal(2, batch.Length);
        Assert.NotNull(batch[^1].Change);
    }

    [Fact]
    public async Task Writes_what_is_left_on_dispose()
    {
        FakeStore store = new();
        await using (HistoryRecorder recorder = new(store))
        {
            await recorder.AddAsync(Reading(0), Ct);
            await recorder.AddAsync(Reading(2), Ct);
        }

        Assert.Equal([2], store.Batches.Select(batch => batch.Length));
    }

    [Fact]
    public async Task Flush_with_nothing_queued_writes_nothing()
    {
        FakeStore store = new();
        HistoryRecorder recorder = new(store);

        Assert.False(await recorder.FlushAsync(Ct));

        Assert.Empty(store.Batches);
        Assert.Empty(store.Prunes);
    }

    [Fact]
    public async Task Prunes_on_the_first_write_and_then_hourly()
    {
        FakeStore store = new();
        HistoryRetention retention = new(TimeSpan.FromDays(1), TimeSpan.FromDays(2));
        HistoryRecorder recorder = new(store, retention, TimeSpan.Zero);

        await recorder.AddAsync(Reading(0), Ct);
        await recorder.AddAsync(Reading(1800), Ct);
        await recorder.AddAsync(Reading(3599), Ct);
        await recorder.AddAsync(Reading(3600), Ct);

        Assert.Equal(4, store.Batches.Count);
        Assert.Equal([T0, T0.AddHours(1)], store.Prunes.Select(prune => prune.Now));
        Assert.All(store.Prunes, prune => Assert.Same(retention, prune.Retention));
    }

    [Fact]
    public async Task A_new_retention_applies_at_the_next_prune()
    {
        FakeStore store = new();
        HistoryRecorder recorder = new(store, flushInterval: TimeSpan.Zero);
        HistoryRetention longer = new(TimeSpan.FromDays(30), TimeSpan.FromDays(365));

        await recorder.AddAsync(Reading(0), Ct);
        recorder.Retention = longer;
        await recorder.AddAsync(Reading(3600), Ct);

        Assert.Equal([HistoryRetention.Default, longer], store.Prunes.Select(prune => prune.Retention));
    }

    [Fact]
    public async Task Drops_the_batch_when_the_store_fails()
    {
        FakeStore store = new() { Fail = true };
        HistoryRecorder recorder = new(store, flushInterval: TimeSpan.Zero);

        await Assert.ThrowsAsync<IOException>(() => recorder.AddAsync(Reading(0), Ct));

        Assert.Equal(0, recorder.PendingCount);
    }

    [Fact]
    public void Rejects_a_negative_flush_interval()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HistoryRecorder(new FakeStore(), flushInterval: TimeSpan.FromSeconds(-1)));
    }

    private static UpsSample Reading(int second, UpsStateChange? change = null) =>
        new(T0.AddSeconds(second), Status: null, Raw: null, Error: null, UpsState.OnMains, change);

    private sealed class FakeStore : IHistoryStore
    {
        public bool Fail { get; init; }

        public List<UpsSample[]> Batches { get; } = [];

        public List<(DateTimeOffset Now, HistoryRetention Retention)> Prunes { get; } = [];

        public Task AppendAsync(IReadOnlyList<UpsSample> samples, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new IOException("disk full");
            }

            Batches.Add([.. samples]);
            return Task.CompletedTask;
        }

        public Task PruneAsync(DateTimeOffset now, HistoryRetention retention, CancellationToken cancellationToken)
        {
            Prunes.Add((now, retention));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<HistorySample>> ReadSamplesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MinuteSummary>> ReadMinutesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<HistoryEvent>> ReadEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
