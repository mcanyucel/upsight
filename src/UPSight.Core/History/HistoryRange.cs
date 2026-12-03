// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;

namespace UPSight.Core.History;

/// <summary>The time ranges the history charts offer, ending now.</summary>
public enum HistoryRange
{
    TenMinutes,
    OneHour,
    OneDay,
    SevenDays,
}

public static class HistoryRanges
{
    /// <summary>All ranges, shortest first.</summary>
    public static IReadOnlyList<HistoryRange> All { get; } =
        [HistoryRange.TenMinutes, HistoryRange.OneHour, HistoryRange.OneDay, HistoryRange.SevenDays];

    public static TimeSpan Duration(this HistoryRange range) => range switch
    {
        HistoryRange.TenMinutes => TimeSpan.FromMinutes(10),
        HistoryRange.OneHour => TimeSpan.FromHours(1),
        HistoryRange.OneDay => TimeSpan.FromDays(1),
        HistoryRange.SevenDays => TimeSpan.FromDays(7),
        _ => throw new ArgumentOutOfRangeException(nameof(range), range, null),
    };

    /// <summary>
    /// True when the range is drawn from the per-minute summaries rather than every reading:
    /// past a day there are too many readings to draw, and the readings are kept only 7 days.
    /// </summary>
    public static bool UsesMinutes(this HistoryRange range) => range.Duration() > TimeSpan.FromDays(1);

    /// <summary>
    /// The periods in [<paramref name="from"/>, <paramref name="to"/>) when the UPS ran on its battery
    /// (low battery included), from the state changes (oldest first, as
    /// <see cref="IHistoryStore.ReadEventsAsync"/> returns them). A period still going at
    /// <paramref name="to"/> ends there.
    /// </summary>
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> OnBatteryPeriods(
        IReadOnlyList<HistoryEvent> events, DateTimeOffset from, DateTimeOffset to)
    {
        ArgumentNullException.ThrowIfNull(events);
        List<(DateTimeOffset, DateTimeOffset)> periods = [];
        DateTimeOffset? start = null;
        foreach (HistoryEvent change in events)
        {
            // A change from Unknown means the app (re)started: a period left open by the last run
            // ends here, as the app last saw it. The charts show the gap in the readings.
            if (start is { } began && (change.From == UpsState.Unknown || !IsOnBattery(change.To)))
            {
                Add(began, change.At);
                start = null;
            }

            if (start is null && IsOnBattery(change.To))
            {
                start = change.At;
            }
        }

        if (start is { } stillGoing)
        {
            Add(stillGoing, to);
        }

        return periods;

        void Add(DateTimeOffset begin, DateTimeOffset end)
        {
            // Clip to the range; a period wholly outside it is dropped.
            DateTimeOffset clippedStart = begin < from ? from : begin;
            DateTimeOffset clippedEnd = end > to ? to : end;
            if (clippedEnd > clippedStart)
            {
                periods.Add((clippedStart, clippedEnd));
            }
        }
    }

    private static bool IsOnBattery(UpsState state) => state is UpsState.OnBattery or UpsState.LowBattery;
}
