// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Interactivity;
using Bridgewiz.AppUpdate;
using UPSight.App.ViewModels;

namespace UPSight.App.Views;

/// <summary>About, as a dialog. Its result is the update that Check now found, or null.</summary>
public partial class AboutWindow : Window
{
    private readonly CancellationTokenSource _closed = new();

    public AboutWindow()
    {
        InitializeComponent();
        Closing += (_, e) => IsAnswered = e.CloseReason == WindowCloseReason.WindowClosing;
        Closed += (_, _) => _closed.Cancel();
    }

    /// <summary>True when the user closed it. False when it closed with the app: that says nothing about the choice.</summary>
    public bool IsAnswered { get; private set; }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private async void OnCheckNow(object? sender, RoutedEventArgs e)
    {
        // Closed meanwhile: the user moved on, so the update is not offered.
        if (DataContext is AboutViewModel about
            && await about.CheckNowAsync(_closed.Token) is { } update
            && !_closed.IsCancellationRequested)
        {
            Close(update);
        }
    }
}
