// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Settings;

namespace UPSight.App.ViewModels;

/// <summary>A time range as the range selector shows it.</summary>
public sealed record RangeOption(HistoryRange Range, string Label);

/// <summary>
/// The History tab: loads the selected time range from the store and keeps it up to date with the
/// live readings. 10 min and 1 h are redrawn with every reading; 24 h and 7 d about once a minute
/// (and at once on a state change for 24 h). Use it on the UI thread only.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    internal static readonly TimeSpan SlowRefresh = TimeSpan.FromMinutes(1);

    // Live readings kept aside, because the recorder writes in batches: a range loaded from the store
    // can miss its last few seconds, and these fill them in.
    private static readonly TimeSpan RecentKept = TimeSpan.FromMinutes(1);

    private readonly IHistoryStore _store;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan> _pollInterval;
    private readonly List<HistorySample> _recent = [];
    private readonly List<HistoryEvent> _recentEvents = [];
    private List<HistorySample> _samples = []; // the shown range, for the ranges drawn from every reading
    private List<HistoryEvent> _events = [];
    private DateTimeOffset _lastShown = DateTimeOffset.MinValue;
    private int _loads; // counts the loads started, so a slow one does not overwrite a newer one
    private bool _loading;

    /// <param name="pollInterval">The poll interval on mains, which tells a gap from the time between readings; null for the default.</param>
    public HistoryViewModel(IHistoryStore store, TimeProvider time, Func<TimeSpan>? pollInterval = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _time = time;
        _pollInterval = pollInterval ?? (() => AppSettings.Default.PollInterval);
        Ranges = [.. HistoryRanges.All.Select(range => new RangeOption(range, Label(range)))];
        SelectedRange = Ranges.First(option => option.Range == HistoryRange.OneHour);
    }

    public IReadOnlyList<RangeOption> Ranges { get; }

    [ObservableProperty]
    public partial RangeOption SelectedRange { get; set; }

    /// <summary>What the charts show. Replaced, never changed, so the view can draw it at any time.</summary>
    [ObservableProperty]
    public partial HistoryChartData? Data { get; private set; }

    /// <summary>Why the history cannot be shown. Null when all is well.</summary>
    [ObservableProperty]
    public partial string? Problem { get; private set; }

    /// <summary>The outcome of the last CSV export, such as "Exported 1,800 readings.".</summary>
    [ObservableProperty]
    public partial string? ExportStatus { get; private set; }

    /// <summary>A file name for the export of the selected range, such as upsight-history-20261203-1420-1h.csv.</summary>
    public string SuggestedExportName =>
        string.Create(CultureInfo.InvariantCulture, $"upsight-history-{_time.GetLocalNow():yyyyMMdd-HHmm}-{FileKey(SelectedRange.Range)}.csv");

    /// <summary>
    /// Writes every reading of the selected range, ending now, as CSV (see <see cref="HistoryCsv"/>),
    /// including the readings the recorder has not written yet. Never throws: the outcome goes to
    /// <see cref="ExportStatus"/>.
    /// </summary>
    /// <param name="open">Opens the file to write; it is disposed here.</param>
    public async Task ExportAsync(Func<Task<Stream>> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        ExportStatus = "Exporting...";
        try
        {
            DateTimeOffset to = _time.GetUtcNow();
            DateTimeOffset from = to - SelectedRange.Range.Duration();
            IReadOnlyList<HistorySample> stored = await _store.ReadSamplesAsync(from, to, CancellationToken.None);
            List<HistorySample> samples = WithRecent(stored, _recent, sample => sample.At);
            samples.RemoveAll(sample => sample.At < from);

            await using Stream stream = await open();
            await Task.Run(() =>
            {
                using StreamWriter writer = new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
                HistoryCsv.Write(writer, samples, TimeZoneInfo.Local);
            });
            ExportStatus = string.Create(CultureInfo.CurrentCulture, $"Exported {samples.Count:N0} readings.");
        }
        catch (Exception ex)
        {
            ExportStatus = $"Export failed: {ex.Message}";
        }
    }

    /// <summary>Loads the selected range from the store, ending now. Never throws.</summary>
    public async Task LoadAsync()
    {
        int load = ++_loads;
        _loading = true;
        HistoryRange range = SelectedRange.Range;
        DateTimeOffset to = _time.GetUtcNow();
        DateTimeOffset from = to - range.Duration();
        try
        {
            IReadOnlyList<HistoryEvent> events = await _store.ReadEventsAsync(from, to, CancellationToken.None);
            if (range.UsesMinutes())
            {
                IReadOnlyList<MinuteSummary> minutes = await _store.ReadMinutesAsync(from, to, CancellationToken.None);
                if (load == _loads)
                {
                    _events = WithRecent(events, _recentEvents, change => change.At);
                    Show(HistoryChartData.FromMinutes(minutes, _events, from, to), to);
                }
            }
            else
            {
                IReadOnlyList<HistorySample> samples = await _store.ReadSamplesAsync(from, to, CancellationToken.None);
                if (load == _loads)
                {
                    _events = WithRecent(events, _recentEvents, change => change.At);
                    _samples = WithRecent(samples, _recent, sample => sample.At);
                    Show(HistoryChartData.FromSamples(_samples, _events, from, to, SampleGap), to);
                }
            }

            if (load == _loads)
            {
                Problem = null;
            }
        }
        catch (Exception ex)
        {
            if (load == _loads)
            {
                Problem = $"History not available: {ex.Message}";
            }
        }
        finally
        {
            if (load == _loads)
            {
                _loading = false;
            }
        }
    }

    /// <summary>Takes a live reading.</summary>
    public void Add(UpsSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        HistorySample row = ToRow(sample);
        Remember(_recent, row, sample.At, recent => recent.At);
        if (sample.Change is { } change)
        {
            HistoryEvent stateChange = new(sample.At, change.From, change.To);
            Remember(_recentEvents, stateChange, sample.At, recent => recent.At);
            _events.Add(stateChange);
        }

        if (_loading)
        {
            return; // the load picks it up from the recent readings
        }

        HistoryRange range = SelectedRange.Range;
        bool slowDue = sample.At - _lastShown >= SlowRefresh;
        if (range.UsesMinutes())
        {
            if (slowDue || sample.Change is not null)
            {
                _ = LoadAsync();
            }

            return;
        }

        DateTimeOffset from = sample.At - range.Duration();
        _samples.Add(row);
        int firstKept = _samples.FindIndex(kept => kept.At >= from); // the newest is always kept
        _samples.RemoveRange(0, firstKept);

        if (range is HistoryRange.TenMinutes or HistoryRange.OneHour || slowDue || sample.Change is not null)
        {
            Show(HistoryChartData.FromSamples(_samples, _events, from, sample.At, SampleGap), sample.At);
        }
    }

    private TimeSpan SampleGap => HistoryChartData.SampleGapFor(_pollInterval());

    partial void OnSelectedRangeChanged(RangeOption value) => _ = LoadAsync();

    private void Show(HistoryChartData data, DateTimeOffset at)
    {
        Data = data;
        _lastShown = at;
    }

    internal static string Label(HistoryRange range) => range switch
    {
        HistoryRange.TenMinutes => "10 min",
        HistoryRange.OneHour => "1 h",
        HistoryRange.OneDay => "24 h",
        HistoryRange.SevenDays => "7 d",
        _ => range.ToString(),
    };

    private static string FileKey(HistoryRange range) => range switch
    {
        HistoryRange.TenMinutes => "10min",
        HistoryRange.OneHour => "1h",
        HistoryRange.OneDay => "24h",
        HistoryRange.SevenDays => "7d",
        _ => range.ToString(),
    };

    private static HistorySample ToRow(UpsSample sample) => new(
        sample.At,
        sample.State,
        sample.Status?.InputVoltage,
        sample.Status?.InputFaultVoltage,
        sample.Status?.OutputVoltage,
        sample.Status?.LoadPercent,
        sample.Status?.InputFrequency,
        sample.Status?.BatteryVoltage,
        sample.Status?.Temperature,
        sample.Status?.Flags);

    // Keeps the last RecentKept of something, by its time.
    private static void Remember<T>(List<T> recent, T item, DateTimeOffset now, Func<T, DateTimeOffset> timeOf)
    {
        recent.Add(item);
        recent.RemoveAll(kept => now - timeOf(kept) > RecentKept);
    }

    // What the store returned, followed by the recent items newer than its last.
    private static List<T> WithRecent<T>(IReadOnlyList<T> stored, List<T> recent, Func<T, DateTimeOffset> timeOf)
    {
        List<T> all = [.. stored];
        DateTimeOffset? last = stored.Count > 0 ? timeOf(stored[^1]) : null;
        all.AddRange(recent.Where(item => last is not { } newest || timeOf(item) > newest));
        return all;
    }
}
