// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Core.History;

namespace UPSight.App.ViewModels;

/// <summary>One quantity over time. Min and max are set only for per-minute summaries.</summary>
public sealed record ChartSeries(double[] Values, double[]? Min = null, double[]? Max = null);

/// <summary>
/// What the history charts draw, ready for the chart library: times as OLE automation dates in local
/// time (what ScottPlot's date axis reads), and NaN where there is no value, which breaks the line.
/// A gap in the readings (the app was not running) gets a NaN point too, so the line does not bridge it.
/// </summary>
public sealed class HistoryChartData
{
    // Never less than this between readings before it counts as a gap.
    private static readonly TimeSpan ShortestSampleGap = TimeSpan.FromSeconds(10);

    // One missing minute is already a gap.
    internal static readonly TimeSpan MinuteGap = TimeSpan.FromSeconds(90);

    private HistoryChartData(
        DateTimeOffset from,
        DateTimeOffset to,
        bool summarized,
        int count,
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> onBattery)
    {
        From = ToChartTime(from);
        To = ToChartTime(to);
        Summarized = summarized;
        Times = new double[count];
        InputVoltage = NewSeries(count, summarized);
        OutputVoltage = NewSeries(count, summarized);
        BatteryVoltage = NewSeries(count, summarized);
        LoadPercent = NewSeries(count, summarized);
        Temperature = NewSeries(count, summarized);
        OnBattery = [.. onBattery.Select(period => (ToChartTime(period.Start), ToChartTime(period.End)))];
    }

    /// <summary>The start of the range.</summary>
    public double From { get; }

    /// <summary>The end of the range (now, when it was built).</summary>
    public double To { get; }

    /// <summary>True for per-minute summaries: the values are averages, with min and max.</summary>
    public bool Summarized { get; }

    public double[] Times { get; }

    public ChartSeries InputVoltage { get; }

    public ChartSeries OutputVoltage { get; }

    public ChartSeries BatteryVoltage { get; }

    public ChartSeries LoadPercent { get; }

    public ChartSeries Temperature { get; }

    /// <summary>When the UPS ran on its battery, for the shaded bands.</summary>
    public IReadOnlyList<(double Start, double End)> OnBattery { get; }

    /// <summary>True when there is not a single value to draw.</summary>
    public bool IsEmpty => Times.Length == 0;

    /// <summary>
    /// The longest time between two readings that is not a gap. Readings come at least once per poll
    /// interval, failed ones included, so a longer silence means the app was not running.
    /// </summary>
    public static TimeSpan SampleGapFor(TimeSpan pollInterval) =>
        TimeSpan.FromTicks(Math.Max(ShortestSampleGap.Ticks, pollInterval.Ticks * 5 / 2));

    /// <summary>From every reading in the range (oldest first).</summary>
    /// <param name="maxGap">The longest time between readings that is not a gap (see <see cref="SampleGapFor"/>).</param>
    public static HistoryChartData FromSamples(
        IReadOnlyList<HistorySample> samples, IReadOnlyList<HistoryEvent> events, DateTimeOffset from, DateTimeOffset to, TimeSpan maxGap)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(events);
        int[] gapsBefore = GapsBefore(samples.Count, i => samples[i].At, maxGap);
        HistoryChartData data = new(from, to, summarized: false, samples.Count + gapsBefore.Length, HistoryRanges.OnBatteryPeriods(events, from, to));

        int row = 0;
        int gap = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            if (gap < gapsBefore.Length && gapsBefore[gap] == i)
            {
                data.SetGap(row++, samples[i - 1].At, samples[i].At);
                gap++;
            }

            HistorySample sample = samples[i];
            data.Times[row] = ToChartTime(sample.At);
            data.InputVoltage.Values[row] = Value(sample.InputVoltage);
            data.OutputVoltage.Values[row] = Value(sample.OutputVoltage);
            data.BatteryVoltage.Values[row] = Value(sample.BatteryVoltage);
            data.LoadPercent.Values[row] = Value(sample.LoadPercent);
            data.Temperature.Values[row] = Value(sample.Temperature);
            row++;
        }

        return data;
    }

    /// <summary>From the per-minute summaries in the range (oldest first). Each is drawn at its minute's middle.</summary>
    public static HistoryChartData FromMinutes(
        IReadOnlyList<MinuteSummary> minutes, IReadOnlyList<HistoryEvent> events, DateTimeOffset from, DateTimeOffset to)
    {
        ArgumentNullException.ThrowIfNull(minutes);
        ArgumentNullException.ThrowIfNull(events);
        int[] gapsBefore = GapsBefore(minutes.Count, i => minutes[i].Start, MinuteGap);
        HistoryChartData data = new(from, to, summarized: true, minutes.Count + gapsBefore.Length, HistoryRanges.OnBatteryPeriods(events, from, to));

        TimeSpan half = TimeSpan.FromSeconds(30);
        int row = 0;
        int gap = 0;
        for (int i = 0; i < minutes.Count; i++)
        {
            if (gap < gapsBefore.Length && gapsBefore[gap] == i)
            {
                data.SetGap(row++, minutes[i - 1].Start + half, minutes[i].Start + half);
                gap++;
            }

            MinuteSummary minute = minutes[i];
            data.Times[row] = ToChartTime(minute.Start + half);
            Set(data.InputVoltage, row, minute.InputVoltage);
            Set(data.OutputVoltage, row, minute.OutputVoltage);
            Set(data.BatteryVoltage, row, minute.BatteryVoltage);
            Set(data.LoadPercent, row, minute.LoadPercent);
            Set(data.Temperature, row, minute.Temperature);
            row++;
        }

        return data;
    }

    /// <summary>The chart's time for an instant: local time as an OLE automation date.</summary>
    public static double ToChartTime(DateTimeOffset at) => at.LocalDateTime.ToOADate();

    /// <summary>
    /// A time axis label: the date at midnight, otherwise the time in the user's short time format,
    /// with seconds only when the tick is not on a whole minute.
    /// </summary>
    public static string TimeLabel(DateTime at, DateTimeFormatInfo format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (at.TimeOfDay == TimeSpan.Zero)
        {
            return at.ToString("d MMM", format);
        }

        return at.ToString(at.Second == 0 ? format.ShortTimePattern : ShortTimeWithSeconds(format), format);
    }

    // The short time pattern with seconds after the minutes: "HH:mm" gives "HH:mm:ss", "h:mm tt"
    // gives "h:mm:ss tt". Not the long pattern, which Windows lets differ (24 h against 12 h), so the
    // labels of one axis would mix "14:53" and "2:53:30 PM".
    private static string ShortTimeWithSeconds(DateTimeFormatInfo format)
    {
        string pattern = format.ShortTimePattern;
        int minutes = pattern.LastIndexOf('m');
        return minutes < 0 ? format.LongTimePattern : pattern.Insert(minutes + 1, ":ss");
    }

    // The indices of the entries that come after a gap longer than maxGap.
    private static int[] GapsBefore(int count, Func<int, DateTimeOffset> timeOf, TimeSpan maxGap) =>
        [.. Enumerable.Range(1, Math.Max(0, count - 1)).Where(i => timeOf(i) - timeOf(i - 1) > maxGap)];

    // A NaN point halfway into the gap, in every series.
    private void SetGap(int row, DateTimeOffset before, DateTimeOffset after)
    {
        Times[row] = ToChartTime(before + ((after - before) / 2));
        foreach (ChartSeries series in new[] { InputVoltage, OutputVoltage, BatteryVoltage, LoadPercent, Temperature })
        {
            series.Values[row] = double.NaN;
            series.Min?[row] = double.NaN;
            series.Max?[row] = double.NaN;
        }
    }

    private static void Set(ChartSeries series, int row, ValueSummary? summary)
    {
        series.Values[row] = summary?.Average ?? double.NaN;
        series.Min![row] = summary?.Min ?? double.NaN;
        series.Max![row] = summary?.Max ?? double.NaN;
    }

    private static ChartSeries NewSeries(int count, bool summarized) =>
        summarized ? new ChartSeries(new double[count], new double[count], new double[count]) : new ChartSeries(new double[count]);

    private static double Value(double? value) => value ?? double.NaN;

    private static double Value(int? value) => value ?? double.NaN;
}
