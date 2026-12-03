// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;

namespace UPSight.Core.Monitoring;

/// <summary>
/// Reads the UPS status at a fixed interval, or one chosen after each reading (see
/// <see cref="PollSchedule"/>), and turns each reading into a <see cref="UpsSample"/> with the UPS
/// state. It only ever sends the Status query.
/// </summary>
/// <remarks>Run one <see cref="ReadAllAsync"/> at a time. The monitor does not dispose the transport.</remarks>
public sealed class UpsMonitor
{
    /// <summary>The interval when none is given. The chip refreshes its reply only every 3 to 4 s.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(2);

    private readonly IUpsTransport _ups;
    private readonly Func<UpsSample, TimeSpan> _intervalAfter;
    private readonly TimeProvider _time;
    private readonly UpsStateTracker _tracker = new();

    /// <param name="ups">The UPS to read. The caller keeps ownership of it.</param>
    /// <param name="interval">The time between readings, or null for <see cref="DefaultInterval"/>.</param>
    /// <param name="time">The clock for the timer and the timestamps, or null for the system clock.</param>
    public UpsMonitor(IUpsTransport ups, TimeSpan? interval = null, TimeProvider? time = null)
        : this(ups, Fixed(interval ?? DefaultInterval), time)
    {
    }

    /// <param name="ups">The UPS to read. The caller keeps ownership of it.</param>
    /// <param name="intervalAfter">
    /// The time from the start of a reading to the next, chosen after each one, such as
    /// <see cref="PollSchedule.After"/>. Zero or less reads again at once.
    /// </param>
    /// <param name="time">The clock for the waits and the timestamps, or null for the system clock.</param>
    public UpsMonitor(IUpsTransport ups, Func<UpsSample, TimeSpan> intervalAfter, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(ups);
        ArgumentNullException.ThrowIfNull(intervalAfter);
        _ups = ups;
        _intervalAfter = intervalAfter;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The state after the last reading: <see cref="UpsState.Unknown"/> before the first.</summary>
    public UpsState State => _tracker.State;

    /// <summary>
    /// Reads the status now and then once per interval, one sample per reading, until
    /// <paramref name="cancellationToken"/> is cancelled (which throws <see cref="OperationCanceledException"/>)
    /// or the caller stops enumerating.
    /// </summary>
    public async IAsyncEnumerable<UpsSample> ReadAllAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        while (true)
        {
            // Timed from the start of the reading, so the interval does not drift with the time a
            // query (or the caller) takes. A reading that is already late happens at once.
            long started = _time.GetTimestamp();
            UpsSample sample = await ReadOnceAsync(cancellationToken).ConfigureAwait(false);
            yield return sample;

            TimeSpan wait = _intervalAfter(sample) - _time.GetElapsedTime(started);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, _time, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private static Func<UpsSample, TimeSpan> Fixed(TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero, nameof(interval));
        return _ => interval;
    }

    // C# does not allow "yield return" inside a try with a catch, so the reading lives here.
    private async Task<UpsSample> ReadOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset at = _time.GetUtcNow();
        string? raw = null;
        string error;
        try
        {
            raw = await _ups.QueryAsync(UpsQuery.Status, cancellationToken).ConfigureAwait(false);
            if (StatusParser.TryParse(raw, out UpsStatus? status))
            {
                UpsStateChange? change = _tracker.Observe(status);
                return new UpsSample(at, status, raw, null, _tracker.State, change);
            }

            error = "not a valid status reply";
        }
        catch (UpsTransportException ex)
        {
            error = ex.Message;
        }

        UpsStateChange? failure = _tracker.ObserveFailure();
        return new UpsSample(at, null, raw, error, _tracker.State, failure);
    }
}
