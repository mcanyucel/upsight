// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;

namespace UPSight.Core.Monitoring;

/// <summary>
/// Reads the UPS status at a fixed interval and turns each reading into a <see cref="UpsSample"/>
/// with the UPS state. It only ever sends the Status query.
/// </summary>
/// <remarks>Run one <see cref="ReadAllAsync"/> at a time. The monitor does not dispose the transport.</remarks>
public sealed class UpsMonitor
{
    /// <summary>The interval when none is given. The chip refreshes its reply only every 3 to 4 s.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(2);

    private readonly IUpsTransport _ups;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _time;
    private readonly UpsStateTracker _tracker = new();

    /// <param name="ups">The UPS to read. The caller keeps ownership of it.</param>
    /// <param name="interval">The time between readings, or null for <see cref="DefaultInterval"/>.</param>
    /// <param name="time">The clock for the timer and the timestamps, or null for the system clock.</param>
    public UpsMonitor(IUpsTransport ups, TimeSpan? interval = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(ups);
        _interval = interval ?? DefaultInterval;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_interval, TimeSpan.Zero, nameof(interval));
        _ups = ups;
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
        // A PeriodicTimer does not drift, and skips ticks that were missed while a query hung.
        using PeriodicTimer timer = new(_interval, _time);
        do
        {
            yield return await ReadOnceAsync(cancellationToken).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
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
