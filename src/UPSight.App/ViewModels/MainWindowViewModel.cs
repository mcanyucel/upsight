// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.App.ViewModels;

/// <summary>The main window: the UPS state and its latest values, as text for now.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private const string NoValue = "-";

    private readonly IUpsSource _source;
    private readonly TimeProvider _time;

    public MainWindowViewModel(IUpsSource source, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(time);
        _source = source;
        _time = time;
        Title = source.IsSimulated ? "UPSight (simulated UPS)" : "UPSight";
    }

    public string Title { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial UpsState State { get; private set; } = UpsState.Unknown;

    public string StateText => State switch
    {
        UpsState.Unknown => "Connecting...",
        UpsState.OnMains => "On mains",
        UpsState.OnBattery => "On battery",
        UpsState.LowBattery => "Battery low",
        UpsState.Fault => "UPS fault",
        UpsState.CommLost => "UPS not answering",
        _ => State.ToString(),
    };

    /// <summary>Why there is no UPS, or the last reading's error. Null when all is well.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    /// <summary>The device name, or its path if it has none.</summary>
    [ObservableProperty]
    public partial string Device { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Input { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Output { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Load { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Frequency { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Battery { get; private set; } = NoValue;

    [ObservableProperty]
    public partial string Temperature { get; private set; } = NoValue;

    /// <summary>The local time of the last good reading.</summary>
    [ObservableProperty]
    public partial string Updated { get; private set; } = NoValue;

    /// <summary>
    /// Opens the UPS and follows it until <paramref name="cancellationToken"/> is cancelled. Never
    /// throws: problems end up in <see cref="Message"/>. Start it on the UI thread; it stays there.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            UpsOpenResult opened = _source.OpenFirst();
            if (opened.Ups is not { } ups)
            {
                Message = opened.Problem;
                return;
            }

            await using (ups)
            {
                Device = ups.Device.Product ?? ups.Device.Path;

                // Made here, not by the container: it needs the transport, which exists only now.
                UpsMonitor monitor = new(ups, time: _time);
                await foreach (UpsSample sample in monitor.ReadAllAsync(cancellationToken))
                {
                    Apply(sample);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
        catch (Exception ex)
        {
            // The loop runs unobserved ("fire and forget"), so nothing may escape it.
            Message = $"Monitoring stopped: {ex.Message}";
        }
    }

    // Updates the properties from one reading. A failed reading keeps the last values.
    internal void Apply(UpsSample sample)
    {
        State = sample.State;
        Message = sample.Error;
        if (sample.Status is not { } status)
        {
            return;
        }

        Input = Number(status.InputVoltage, "0.0", "V");
        Output = Number(status.OutputVoltage, "0.0", "V");
        Load = Number(status.LoadPercent, "0", "%");
        Frequency = Number(status.InputFrequency, "0.0", "Hz");
        Battery = Number(status.BatteryVoltage, "0.0", "V");
        Temperature = Number(status.Temperature, "0.0", "°C");
        Updated = sample.At.ToLocalTime().ToString("T", CultureInfo.CurrentCulture);
    }

    // The UI follows the user's language (a decimal comma in Turkish), unlike the CLI's logs.
    private static string Number(double? value, string format, string unit) =>
        value is { } number ? $"{number.ToString(format, CultureInfo.CurrentCulture)} {unit}" : NoValue;

    private static string Number(int? value, string format, string unit) =>
        value is { } number ? $"{number.ToString(format, CultureInfo.CurrentCulture)} {unit}" : NoValue;
}
