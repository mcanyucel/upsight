// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;

namespace UPSight.Transport.Mock;

/// <summary>
/// A transport that answers from a script instead of a real UPS. Used by tests, and later by
/// the CLI and the app to run without hardware.
/// </summary>
/// <remarks>
/// Each query has its own list of steps, used in order. The last step repeats forever,
/// because a real UPS keeps reporting its last state.
/// </remarks>
public sealed class MockTransport : IUpsTransport
{
    /// <summary>The device a mock reports when none is given.</summary>
    public static readonly UpsDeviceInfo DefaultDevice = new("mock://ups", 0x0001, 0x0000, "Mock UPS");

    private readonly Dictionary<UpsQuery, Queue<Step>> _steps = [];
    private readonly List<UpsQuery> _received = [];
    private readonly Lock _lock = new();
    private bool _disposed;

    public MockTransport(UpsDeviceInfo? device = null) => Device = device ?? DefaultDevice;

    public UpsDeviceInfo Device { get; }

    /// <summary>
    /// Every query asked so far, in order, including the ones that failed.
    /// </summary>
    public IReadOnlyList<UpsQuery> Received
    {
        get
        {
            lock (_lock)
            {
                return [.. _received];
            }
        }
    }

    /// <summary>A mock that answers like the reference unit, idle on mains with a full battery.</summary>
    public static MockTransport ReferenceUnit() => new MockTransport()
        .Reply(UpsQuery.Status, "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r")
        .Reply(UpsQuery.Info, "#" + new string(' ', 15) + " " + new string(' ', 10) + " " + "V3.8      " + "\r")
        .Reply(UpsQuery.Rating, "#   .   .  24.00   . \r");

    /// <summary>
    /// A mock that plays back a recording (a dump file): each reply or error comes back in the
    /// order it was recorded, and the last one of each query repeats.
    /// </summary>
    /// <remarks>
    /// Timings are not played back; the caller decides the pace. A query with nothing recorded
    /// fails with a communication error, as a UPS that does not answer would.
    /// </remarks>
    public static MockTransport FromRecording(Recording recording)
    {
        ArgumentNullException.ThrowIfNull(recording);

        var ups = new MockTransport(recording.Device);
        foreach (RecordedReading reading in recording.Readings)
        {
            if (reading.Reply is { } reply)
            {
                ups.Reply(reading.Query, reply);
            }
            else
            {
                ups.Fail(reading.Query, reading.Error ?? "Failed (no message was recorded).");
            }
        }

        foreach (UpsQuery query in Enum.GetValues<UpsQuery>())
        {
            if (!ups._steps.ContainsKey(query))
            {
                ups.Fail(query, $"The recording has no {query} reply.");
            }
        }

        return ups;
    }

    /// <summary>Adds a step: the next <paramref name="query"/> returns <paramref name="reply"/>.</summary>
    public MockTransport Reply(UpsQuery query, string reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        return Add(query, new Step(reply, null));
    }

    /// <summary>Adds a step: the next <paramref name="query"/> throws <see cref="UpsTransportException"/>.</summary>
    public MockTransport Fail(UpsQuery query, string message = "Simulated communication failure.") =>
        Add(query, new Step(null, message));

    private MockTransport Add(UpsQuery query, Step step)
    {
        _ = StringDescriptorIndex.For(query);
        lock (_lock)
        {
            if (!_steps.TryGetValue(query, out Queue<Step>? queue))
            {
                queue = new Queue<Step>();
                _steps[query] = queue;
            }

            queue.Enqueue(step);
        }

        return this;
    }

    public ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        return ValueTask.CompletedTask;
    }

    public async Task<string> QueryAsync(UpsQuery query, CancellationToken cancellationToken = default)
    {
        // Same check, and the same exception, as the real transport.
        _ = StringDescriptorIndex.For(query);

        // Return to the caller first, like a real device call does, so code that only works
        // when the reply comes back immediately fails in tests too.
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();

        Step step;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _received.Add(query);

            if (!_steps.TryGetValue(query, out Queue<Step>? queue))
            {
                throw new InvalidOperationException($"The mock has no step for the {query} query.");
            }

            step = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        }

        return step.Reply ?? throw new UpsTransportException(step.Failure!);
    }

    /// <summary>
    /// Exactly one of the two is set.
    /// </summary>
    private sealed record Step(string? Reply, string? Failure);
}
