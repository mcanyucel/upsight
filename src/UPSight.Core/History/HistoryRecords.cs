// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.Core.History;

/// <summary>
/// One stored reading. The values are null when the reading failed (then only the state is known)
/// or when the UPS left the field empty.
/// </summary>
public readonly record struct HistorySample(
    DateTimeOffset At,
    UpsState State,
    double? InputVoltage,
    double? InputFaultVoltage,
    double? OutputVoltage,
    int? LoadPercent,
    double? InputFrequency,
    double? BatteryVoltage,
    double? Temperature,
    UpsStatusFlags? Flags);

/// <summary>The lowest, average and highest value of one quantity over a minute.</summary>
public readonly record struct ValueSummary(double Min, double Average, double Max);

/// <summary>
/// The readings of one minute, summarized. <see cref="Count"/> counts every reading, failed ones
/// included; a value is null when no reading in the minute had it.
/// </summary>
public readonly record struct MinuteSummary(
    DateTimeOffset Start,
    int Count,
    ValueSummary? InputVoltage,
    ValueSummary? OutputVoltage,
    ValueSummary? LoadPercent,
    ValueSummary? InputFrequency,
    ValueSummary? BatteryVoltage,
    ValueSummary? Temperature);

/// <summary>A change of the UPS state, such as a power cut (OnMains to OnBattery).</summary>
public readonly record struct HistoryEvent(DateTimeOffset At, UpsState From, UpsState To);

/// <summary>How long the history keeps its readings. State changes are kept forever.</summary>
/// <param name="Samples">Every reading, at the poll rate.</param>
/// <param name="Minutes">The per-minute summaries.</param>
public sealed record HistoryRetention(TimeSpan Samples, TimeSpan Minutes)
{
    /// <summary>A week of readings and a month of per-minute summaries.</summary>
    public static HistoryRetention Default { get; } = new(TimeSpan.FromDays(7), TimeSpan.FromDays(30));
}
