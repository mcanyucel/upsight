// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>
/// Wraps another transport and writes down every query: when it was sent, how long it took,
/// and the raw reply or the error. Queries pass through unchanged.
/// </summary>
/// <remarks>
/// Only answers and communication errors are recorded. A cancelled query is not, because the
/// UPS never got to answer it. Disposing this disposes the wrapped transport.
/// </remarks>
public sealed class RecordingTransport : IUpsTransport
{
    private readonly IUpsTransport _inner;
    private readonly TimeProvider _time;
    private readonly long _start;
    private readonly List<RecordedReading> _readings = [];
    private readonly Lock _lock = new();

    /// <param name="inner">The transport to record.</param>
    /// <param name="time">The clock for the timings. Tests pass their own; normally leave it out.</param>
    public RecordingTransport(IUpsTransport inner, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _time = time ?? TimeProvider.System;
        _start = _time.GetTimestamp();
    }

    public UpsDeviceInfo Device => _inner.Device;

    /// <summary>Every recorded query so far, in order.</summary>
    public IReadOnlyList<RecordedReading> Readings
    {
        get
        {
            lock (_lock)
            {
                return [.. _readings];
            }
        }
    }

    public async Task<string> QueryAsync(UpsQuery query, CancellationToken cancellationToken = default)
    {
        long sent = _time.GetTimestamp();
        try
        {
            string reply = await _inner.QueryAsync(query, cancellationToken).ConfigureAwait(false);
            Add(new RecordedReading(_time.GetElapsedTime(_start, sent), query, _time.GetElapsedTime(sent), reply, null));
            return reply;
        }
        catch (UpsTransportException ex)
        {
            Add(new RecordedReading(_time.GetElapsedTime(_start, sent), query, _time.GetElapsedTime(sent), null, ex.Message));
            throw;
        }
    }

    public ValueTask DisposeAsync() => _inner.DisposeAsync();

    private void Add(RecordedReading reading)
    {
        lock (_lock)
        {
            _readings.Add(reading);
        }
    }
}
