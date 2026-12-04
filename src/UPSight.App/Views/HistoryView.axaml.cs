// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using ScottPlot;
using UPSight.App.ViewModels;

namespace UPSight.App.Views;

/// <summary>
/// The History tab: four stacked charts on one time axis. ScottPlot is driven from code, so this is
/// the glue between <see cref="HistoryViewModel.Data"/> and the charts; it holds no logic of its own.
/// </summary>
public partial class HistoryView : UserControl
{
    private const float AxisWidth = 56; // the same for every chart, so their data areas line up

    private static readonly Color Amber = Color.FromHex("#B26A00"); // the "on battery" badge colour
    private static readonly Color InputColor = Color.FromHex("#42A5F5");
    private static readonly Color OutputColor = Color.FromHex("#AB47BC");
    private static readonly Color BatteryColor = Color.FromHex("#66BB6A");
    private static readonly Color LoadColor = Color.FromHex("#26C6DA");
    private static readonly Color TemperatureColor = Color.FromHex("#EF5350");

    private readonly Plot _voltage;
    private readonly Plot _battery;
    private readonly Plot _load;
    private readonly Plot _temperature;
    private readonly Plot[] _plots;

    private HistoryViewModel? _viewModel;
    private (double Left, double Right)? _autoX; // the time range Draw last set; another means the user zoomed
    private double _shownWidth;

    public HistoryView()
    {
        InitializeComponent();

        while (Chart.Multiplot.Count() < 4)
        {
            Chart.Multiplot.AddPlot();
        }

        _plots = Chart.Multiplot.GetPlots()[..4];
        (_voltage, _battery, _load, _temperature) = (_plots[0], _plots[1], _plots[2], _plots[3]);
        Chart.Multiplot.Layout = new ScottPlot.MultiplotLayouts.Rows();
        Chart.Multiplot.SharedAxes.ShareX(_plots);

        SetUp(_voltage, "Voltage (V)");
        SetUp(_battery, "Battery (V)");
        SetUp(_load, "Load (%)");
        SetUp(_temperature, "Temperature (°C)");
        // One set of time labels, under the last chart. (Multiplot.CollapseVertically does not
        // support date axes in ScottPlot 5.1.59.) The grid still follows the hidden ticks.
        foreach (Plot plot in _plots[..^1])
        {
            lock (plot.Sync)
            {
                plot.Axes.Bottom.TickLabelStyle.IsVisible = false;
                plot.Axes.Bottom.MajorTickStyle.Length = 0;
                plot.Axes.Bottom.MinorTickStyle.Length = 0;
                plot.Axes.Bottom.MinimumSize = 0;
                plot.Axes.Bottom.MaximumSize = 6;
            }
        }

        ApplyTheme();

        ActualThemeVariantChanged += (_, _) =>
        {
            ApplyTheme();
            Draw();
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        _viewModel?.PropertyChanged -= OnViewModelChanged;
        _viewModel = DataContext as HistoryViewModel;
        _viewModel?.PropertyChanged += OnViewModelChanged;
        _autoX = null;
        Draw();
        base.OnDataContextChanged(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryViewModel.Data))
        {
            Draw();
        }
    }

    private void OnResetZoom(object? sender, RoutedEventArgs e)
    {
        _autoX = null;
        Draw();
    }

    // The file dialog is the view's part; the view model writes the file and reports the outcome.
    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } viewModel || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        IStorageFile? file;
        try
        {
            file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export history",
                SuggestedFileName = viewModel.SuggestedExportName,
                DefaultExtension = "csv",
                FileTypeChoices = [new FilePickerFileType("CSV file") { Patterns = ["*.csv"] }],
                ShowOverwritePrompt = true,
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return; // no file dialog: nothing to do
        }

        if (file is not null)
        {
            using (file)
            {
                await viewModel.ExportAsync(file.OpenWriteAsync);
            }
        }
    }

    private static void SetUp(Plot plot, string title)
    {
        lock (plot.Sync)
        {
            plot.Axes.DateTimeTicksBottom().TickGenerator = new ScottPlot.TickGenerators.DateTimeAutomatic
            {
                LabelFormatter = at => HistoryChartData.TimeLabel(at, CultureInfo.CurrentCulture.DateTimeFormat),
            };
            plot.Axes.Left.MinimumSize = AxisWidth;
            plot.Axes.Left.MaximumSize = AxisWidth;
            plot.YLabel(title, 12);
        }
    }

    private void ApplyTheme()
    {
        bool dark = ActualThemeVariant == ThemeVariant.Dark;
        Color ink = dark ? Color.FromHex("#C8C8C8") : Color.FromHex("#404040");

        // Opaque, in the window's colour. With a transparent background, the chart drawn a second
        // time over the first (seen after the redraw for a new reading, 2026-12-04) doubled every
        // see-through part: the grid went from 12 % to 22 % grey and back on Reset zoom.
        Color background = WindowBackground(dark);
        PlotStyle style = new()
        {
            FigureBackgroundColor = background,
            DataBackgroundColor = background,
            AxisColor = ink,
            GridMajorLineColor = ink.WithAlpha(0.15),
            LegendBackgroundColor = dark ? Color.FromHex("#202020") : Colors.White,
            LegendFontColor = ink,
            LegendOutlineColor = ink.WithAlpha(0.3),
        };

        foreach (Plot plot in _plots)
        {
            lock (plot.Sync)
            {
                style.Apply(plot);
            }
        }
    }

    private Color WindowBackground(bool dark) =>
        Avalonia.Application.Current?.TryGetResource("SystemControlBackgroundAltHighBrush", ActualThemeVariant, out object? value) == true
        && value is Avalonia.Media.ISolidColorBrush { Color: var color }
            ? new Color(color.R, color.G, color.B)
            : dark ? Colors.Black : Colors.White;

    // Replaces what the charts show. Follows the newest readings unless the user zoomed or panned.
    private void Draw()
    {
        HistoryChartData? data = _viewModel?.Data;
        EmptyNote.IsVisible = data is null || data.IsEmpty;

        bool follow = data is not null && (_autoX is not { } auto || IsShowing(auto) || data.To - data.From != _shownWidth);
        foreach (Plot plot in _plots)
        {
            lock (plot.Sync)
            {
                plot.Clear();
            }
        }

        if (data is not null)
        {
            lock (_voltage.Sync)
            {
                Bands(_voltage, data);
                Line(_voltage, data, data.InputVoltage, InputColor, "Input");
                Line(_voltage, data, data.OutputVoltage, OutputColor, "Output");
                _voltage.ShowLegend(Alignment.UpperLeft);
            }

            SingleLine(_battery, data, data.BatteryVoltage, BatteryColor);
            SingleLine(_load, data, data.LoadPercent, LoadColor);
            SingleLine(_temperature, data, data.Temperature, TemperatureColor);

            foreach (Plot plot in _plots)
            {
                lock (plot.Sync)
                {
                    if (follow)
                    {
                        plot.Axes.SetLimitsX(data.From, data.To);
                    }

                    plot.Axes.AutoScaleY();
                }
            }

            if (follow)
            {
                _autoX = (data.From, data.To);
            }

            _shownWidth = data.To - data.From;
        }

        Chart.Refresh();
    }

    private static void SingleLine(Plot plot, HistoryChartData data, ChartSeries series, Color color)
    {
        lock (plot.Sync)
        {
            Bands(plot, data);
            Line(plot, data, series, color, label: null);
        }
    }

    // Amber where the UPS ran on its battery, behind the lines.
    private static void Bands(Plot plot, HistoryChartData data)
    {
        foreach ((double start, double end) in data.OnBattery)
        {
            plot.Add.HorizontalSpan(start, end, Amber.WithAlpha(0.3));
        }
    }

    // The values as a line; for per-minute summaries also a light band from min to max.
    private static void Line(Plot plot, HistoryChartData data, ChartSeries series, Color color, string? label)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (series is { Min: { } min, Max: { } max })
        {
            // One fill per stretch without gaps: a fill does not break at NaN the way a line does.
            foreach (System.Range stretch in Stretches(series.Values))
            {
                var fill = plot.Add.FillY(data.Times[stretch], min[stretch], max[stretch]);
                fill.FillColor = color.WithAlpha(0.2);
                fill.LineWidth = 0;
            }
        }

        var line = plot.Add.Scatter(data.Times, series.Values, color);
        line.MarkerSize = 0;
        line.LineWidth = 1.5f;
        if (label is not null)
        {
            line.LegendText = label;
        }
    }

    // The index ranges of the values between NaNs.
    private static IEnumerable<System.Range> Stretches(double[] values)
    {
        int start = -1;
        for (int i = 0; i <= values.Length; i++)
        {
            bool hasValue = i < values.Length && !double.IsNaN(values[i]);
            if (hasValue && start < 0)
            {
                start = i;
            }
            else if (!hasValue && start >= 0)
            {
                yield return start..i;
                start = -1;
            }
        }
    }

    // True when the charts still show the range Draw last set (the user has not zoomed or panned).
    private bool IsShowing((double Left, double Right) range)
    {
        AxisLimits limits;
        lock (_voltage.Sync)
        {
            limits = _voltage.Axes.GetLimits();
        }

        double tolerance = (range.Right - range.Left) * 1e-6;
        return Math.Abs(limits.Left - range.Left) <= tolerance && Math.Abs(limits.Right - range.Right) <= tolerance;
    }
}
