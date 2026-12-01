// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using UPSight.Core.Monitoring;

namespace UPSight.App.Views;

/// <summary>The state badge colour. Saturated colours with white text read well in light and dark themes.</summary>
public sealed class UpsStateBrushConverter : IValueConverter
{
    public static readonly UpsStateBrushConverter Instance = new();

    public static readonly IBrush Ok = new ImmutableSolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));      // green
    public static readonly IBrush Warning = new ImmutableSolidColorBrush(Color.FromRgb(0xB2, 0x6A, 0x00)); // amber
    public static readonly IBrush Alarm = new ImmutableSolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));   // red
    public static readonly IBrush Neutral = new ImmutableSolidColorBrush(Color.FromRgb(0x61, 0x61, 0x61)); // grey

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        UpsState.OnMains => Ok,
        UpsState.OnBattery => Warning,

        // Not answering is an alarm too: a power cut would go unnoticed.
        UpsState.LowBattery or UpsState.Fault or UpsState.CommLost => Alarm,
        _ => Neutral,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
