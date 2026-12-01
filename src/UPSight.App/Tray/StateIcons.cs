// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using UPSight.App.Views;
using UPSight.Core.Monitoring;

namespace UPSight.App.Tray;

/// <summary>
/// Icons for the tray and the window: a battery on a rounded square in the state badge's colour.
/// Drawn at run time, so there are no image files to keep in step with the colours.
/// </summary>
internal static class StateIcons
{
    private const int Size = 32;

    private static readonly Dictionary<UpsState, WindowIcon> Cache = [];

    /// <summary>The icon for a state. Call it on the UI thread, after Avalonia has started.</summary>
    public static WindowIcon For(UpsState state)
    {
        if (!Cache.TryGetValue(state, out WindowIcon? icon))
        {
            icon = new WindowIcon(Draw(Brush(state)));
            Cache[state] = icon;
        }

        return icon;
    }

    /// <summary>Saves the icon for a state as a PNG file, for places that need a file (toasts).</summary>
    public static void SavePng(UpsState state, string path)
    {
        using RenderTargetBitmap bitmap = Draw(Brush(state));
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    private static IBrush Brush(UpsState state) =>
        (IBrush)UpsStateBrushConverter.Instance.Convert(state, typeof(IBrush), null, System.Globalization.CultureInfo.InvariantCulture)!;

    private static RenderTargetBitmap Draw(IBrush background)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(Size, Size), new Vector(96, 96));
        using DrawingContext context = bitmap.CreateDrawingContext();
        context.DrawRectangle(background, null, new RoundedRect(new Rect(0, 0, Size, Size), 7));

        // A battery: outlined body, solid terminal on the right.
        var outline = new Pen(Brushes.White, 2.5);
        context.DrawRectangle(null, outline, new Rect(5.5, 10.5, 18, 11), 2, 2);
        context.DrawRectangle(Brushes.White, null, new Rect(24.5, 13.5, 3, 5));
        context.DrawRectangle(Brushes.White, null, new Rect(9, 14, 11, 4));
        return bitmap;
    }
}
