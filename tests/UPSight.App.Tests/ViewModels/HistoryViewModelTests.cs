// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using UPSight.App.ViewModels;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.App.Tests.ViewModels;

public sealed class HistoryViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Starts_with_the_last_hour_of_readings()
    {
        FakeStore store = new() { Samples = [Stored(-7200), Stored(-1800), Stored(-60)] };
        HistoryViewModel history = new(store, new FixedClock(Now));

        await history.LoadAsync();

        Assert.Equal(HistoryRange.OneHour, history.SelectedRange.Range);
        HistoryChartData data = Assert.IsType<HistoryChartData>(history.Data);
        Assert.False(data.Summarized);
        Assert.Equal(2, data.InputVoltage.Values.Count(value => !double.IsNaN(value)));
        Assert.Equal(HistoryChartData.ToChartTime(Now.AddHours(-1)), data.From);
        Assert.Equal(HistoryChartData.ToChartTime(Now), data.To);
        Assert.Null(history.Problem);
    }

    [Fact]
    public async Task Seven_days_are_drawn_from_the_minute_summaries()
    {
        FakeStore store = new()
        {
            Minutes = [new MinuteSummary(Now.AddDays(-1), 30, new ValueSummary(1, 2, 3), null, null, null, null, null)],
        };
        HistoryViewModel history = new(store, new FixedClock(Now));

        history.SelectedRange = Range(history, HistoryRange.SevenDays);
        await store.Idle();

        Assert.True(history.Data?.Summarized);
        Assert.Equal([2], history.Data!.InputVoltage.Values);
    }

    [Fact]
    public async Task Short_ranges_are_redrawn_with_every_reading()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now));
        await history.LoadAsync();

        history.Add(Live(2));
        HistoryChartData first = history.Data!;
        history.Add(Live(4));

        Assert.NotSame(first, history.Data);
        Assert.Equal(2, history.Data!.Times.Length);
        Assert.Equal(HistoryChartData.ToChartTime(Now.AddSeconds(4)), history.Data.To);
    }

    [Fact]
    public async Task A_day_is_redrawn_once_a_minute_and_on_a_state_change()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now));
        history.SelectedRange = Range(history, HistoryRange.OneDay);
        await history.LoadAsync();
        HistoryChartData loaded = history.Data!;

        history.Add(Live(2));
        Assert.Same(loaded, history.Data);

        history.Add(Live(60));
        HistoryChartData minuteLater = history.Data!;
        Assert.NotSame(loaded, minuteLater);

        history.Add(Live(62, new UpsStateChange(UpsState.OnMains, UpsState.OnBattery)));
        Assert.NotSame(minuteLater, history.Data);

        history.Add(Live(122)); // the band grows with the redraws
        Assert.Equal(
            [(HistoryChartData.ToChartTime(Now.AddSeconds(62)), HistoryChartData.ToChartTime(Now.AddSeconds(122)))],
            history.Data!.OnBattery);
    }

    [Fact]
    public async Task Readings_not_yet_stored_still_show_after_a_reload()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now.AddSeconds(10)));
        history.Add(Live(2));
        history.Add(Live(4));

        await history.LoadAsync(); // the store has nothing: the recorder has not written yet

        Assert.Equal(2, history.Data!.Times.Length);
    }

    [Fact]
    public async Task Readings_older_than_the_range_drop_out()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now));
        history.SelectedRange = Range(history, HistoryRange.TenMinutes);
        await history.LoadAsync();

        history.Add(Live(0));
        history.Add(Live(300));
        history.Add(Live(601));

        Assert.Equal(
            [HistoryChartData.ToChartTime(Now.AddSeconds(300)), HistoryChartData.ToChartTime(Now.AddSeconds(601))],
            history.Data!.Times.Where((_, i) => !double.IsNaN(history.Data.InputVoltage.Values[i])));
    }

    [Fact]
    public async Task A_slow_load_does_not_overwrite_a_newer_one()
    {
        FakeStore store = new();
        HistoryViewModel history = new(store, new FixedClock(Now));

        store.Hold = new TaskCompletionSource();
        history.SelectedRange = Range(history, HistoryRange.SevenDays); // held
        TaskCompletionSource held = store.Hold;
        store.Hold = null;
        await history.LoadAsync(); // still 7 d, but newer
        HistoryChartData newer = history.Data!;
        held.SetResult();
        await store.Idle();

        Assert.Same(newer, history.Data);
    }

    [Fact]
    public async Task Says_why_the_history_cannot_be_shown()
    {
        HistoryViewModel history = new(new FakeStore { Problem = "locked" }, new FixedClock(Now));

        await history.LoadAsync();

        Assert.Equal("History not available: locked", history.Problem);
        Assert.Null(history.Data);
    }

    [Fact]
    public async Task Exports_the_selected_range_with_the_readings_not_yet_stored()
    {
        FakeStore store = new() { Samples = [Stored(-7200), Stored(-60)] };
        HistoryViewModel history = new(store, new FixedClock(Now.AddSeconds(10)));
        history.Add(Live(2)); // not in the store yet
        MemoryStream file = new();

        await history.ExportAsync(() => Task.FromResult<Stream>(file));

        string[] lines = Encoding.UTF8.GetString(file.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(HistoryCsv.Header, lines[0]);
        Assert.Equal(3, lines.Length); // the header, the stored reading of the last hour, the live one
        Assert.Equal("Exported 2 readings.", history.ExportStatus);
        Assert.False(file.CanWrite); // closed
    }

    [Fact]
    public async Task Says_why_the_export_failed()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now));

        await history.ExportAsync(() => throw new UnauthorizedAccessException("read-only folder"));

        Assert.Equal("Export failed: read-only folder", history.ExportStatus);
    }

    [Fact]
    public void Suggests_a_file_name_with_the_time_and_range()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now));
        history.SelectedRange = Range(history, HistoryRange.SevenDays);

        Assert.Equal("upsight-history-20261203-1200-7d.csv", history.SuggestedExportName);
    }

    [Fact]
    public void Labels_every_range()
    {
        HistoryViewModel history = new(new FakeStore(), new FixedClock(Now));

        Assert.Equal(["10 min", "1 h", "24 h", "7 d"], history.Ranges.Select(option => option.Label));
    }

    private static RangeOption Range(HistoryViewModel history, HistoryRange range) =>
        history.Ranges.Single(option => option.Range == range);

    private static HistorySample Stored(int second) =>
        new(Now.AddSeconds(second), UpsState.OnMains, 228, 0, 227, 13, 50, 27.1, 29, UpsStatusFlags.StandbyType);

    private static UpsSample Live(int second, UpsStateChange? change = null) =>
        new(
            Now.AddSeconds(second),
            new UpsStatus(228, 0, 227, 13, 50, 27.1, 29, UpsStatusFlags.StandbyType, "raw"),
            "raw",
            Error: null,
            change?.To ?? UpsState.OnMains,
            change);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class FakeStore : IHistoryStore
    {
        private readonly List<Task> _reads = [];

        public IReadOnlyList<HistorySample> Samples { get; init; } = [];

        public IReadOnlyList<MinuteSummary> Minutes { get; init; } = [];

        public string? Problem { get; init; }

        /// <summary>When set, reads wait for it.</summary>
        public TaskCompletionSource? Hold { get; set; }

        public Task Idle() => Task.WhenAll(_reads);

        public Task AppendAsync(IReadOnlyList<UpsSample> samples, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task PruneAsync(DateTimeOffset now, HistoryRetention retention, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<HistorySample>> ReadSamplesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Read<HistorySample>(() => [.. Samples.Where(sample => sample.At >= from && sample.At < to)]);

        public Task<IReadOnlyList<MinuteSummary>> ReadMinutesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Read<MinuteSummary>(() => [.. Minutes.Where(minute => minute.Start >= from && minute.Start < to)]);

        public Task<IReadOnlyList<HistoryEvent>> ReadEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Read<HistoryEvent>(() => []);

        private Task<IReadOnlyList<T>> Read<T>(Func<IReadOnlyList<T>> rows)
        {
            Task<IReadOnlyList<T>> read = ReadAsync(rows, Hold?.Task);
            _reads.Add(read);
            return read;
        }

        private async Task<IReadOnlyList<T>> ReadAsync<T>(Func<IReadOnlyList<T>> rows, Task? hold)
        {
            if (hold is not null)
            {
                await hold;
            }

            return Problem is null ? rows() : throw new IOException(Problem);
        }
    }
}
