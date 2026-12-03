// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;

namespace UPSight.Core.History;

/// <summary>
/// Where the readings are kept: every reading, a per-minute summary of them, and the state changes.
/// Time ranges include <c>from</c> and exclude <c>to</c>. Results come oldest first.
/// </summary>
public interface IHistoryStore
{
    /// <summary>
    /// Stores the readings (oldest first) and their state changes, and updates the per-minute
    /// summaries of the minutes they fall in.
    /// </summary>
    Task AppendAsync(IReadOnlyList<UpsSample> samples, CancellationToken cancellationToken);

    /// <summary>Deletes readings and summaries older than <paramref name="retention"/> allows.</summary>
    Task PruneAsync(DateTimeOffset now, HistoryRetention retention, CancellationToken cancellationToken);

    Task<IReadOnlyList<HistorySample>> ReadSamplesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>The summaries of the minutes that start in the range.</summary>
    Task<IReadOnlyList<MinuteSummary>> ReadMinutesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>
    /// The state changes in the range, preceded by the last change before it (if any), so the state
    /// at <paramref name="from"/> is known.
    /// </summary>
    Task<IReadOnlyList<HistoryEvent>> ReadEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
