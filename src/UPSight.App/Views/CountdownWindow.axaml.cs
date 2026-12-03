// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Interactivity;
using UPSight.App.ViewModels;

namespace UPSight.App.Views;

/// <summary>
/// The shutdown countdown, on top of every other window. Only Cancel or the end of the countdown
/// closes it: closing it by hand would hide the countdown without stopping it.
/// </summary>
public partial class CountdownWindow : Window
{
    private bool _closeAllowed;

    public CountdownWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    /// <summary>Closes it for good; the countdown has ended or stopped.</summary>
    public void CloseNow()
    {
        _closeAllowed = true;
        Close();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // Windows shutting down or logging off must always win.
        if (!_closeAllowed && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => (DataContext as ShutdownViewModel)?.Cancel();
}
