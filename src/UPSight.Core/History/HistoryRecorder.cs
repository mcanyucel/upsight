// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;

namespace UPSight.Core.History;

/// <summary>
/// Writes the readings to an <see cref="IHistoryStore"/> in batches, to spare the disk. A batch is
/// written when its oldest reading is <see cref="DefaultFlushInterval"/> old, at once when a reading
/// changes the state (a power cut is on disk before anything else happens), and on dispose. Old
/// history is pruned on the first write and then every <see cref="PruneInterval"/>.
/// </summary>
/// <remarks>
/// It goes by the readings' own times, not a clock. Not thread-safe: feed it from one poll loop.
/// </remarks>
public sealed class HistoryRecorder : IAsyncDisposable
{
    public static readonly TimeSpan DefaultFlushInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan PruneInterval = TimeSpan.FromHours(1);

    private readonly IHistoryStore _store;
    private readonly TimeSpan _flushInterval;
    private readonly List<UpsSample> _pending = [];
    private DateTimeOffset? _lastPrune;

    public HistoryRecorder(IHistoryStore store, HistoryRetention? retention = null, TimeSpan? flushInterval = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        TimeSpan interval = flushInterval ?? DefaultFlushInterval;
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.Zero, nameof(flushInterval));
        _store = store;
        Retention = retention ?? HistoryRetention.Default;
        _flushInterval = interval;
    }

    /// <summary>How long the store keeps the history. A new value applies at the next prune.</summary>
    public HistoryRetention Retention
    {
        get;
        set => field = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The readings not written yet.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>Queues a reading, and writes the queue if it is due.</summary>
    /// <returns>True when it wrote the queue.</returns>
    /// <exception cref="Exception">Whatever the store throws. The batch is dropped then.</exception>
    public async Task<bool> AddAsync(UpsSample sample, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sample);
        _pending.Add(sample);
        return (sample.Change is not null || sample.At - _pending[0].At >= _flushInterval)
            && await FlushAsync(cancellationToken);
    }

    /// <summary>Writes the queued readings now, then prunes if that is due.</summary>
    /// <returns>True when it wrote something; false when nothing was queued.</returns>
    public async Task<bool> FlushAsync(CancellationToken cancellationToken)
    {
        if (_pending.Count == 0)
        {
            return false;
        }

        UpsSample[] batch = [.. _pending];
        _pending.Clear(); // even if the write fails: a broken database must not fill the memory
        await _store.AppendAsync(batch, cancellationToken);

        DateTimeOffset now = batch[^1].At;
        if (_lastPrune is not { } last || now - last >= PruneInterval)
        {
            _lastPrune = now;
            await _store.PruneAsync(now, Retention, cancellationToken);
        }

        return true;
    }

    /// <summary>Writes what is left.</summary>
    public async ValueTask DisposeAsync() => await FlushAsync(CancellationToken.None);
}
