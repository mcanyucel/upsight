// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Interactivity;
using UPSight.App.ViewModels;

namespace UPSight.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    /// <summary>The user asks for the About window.</summary>
    public event EventHandler? AboutRequested;

    private void OnSave(object? sender, RoutedEventArgs e) => (DataContext as SettingsViewModel)?.Save();

    private void OnRevert(object? sender, RoutedEventArgs e) => (DataContext as SettingsViewModel)?.Revert();

    private void OnAbout(object? sender, RoutedEventArgs e) => AboutRequested?.Invoke(this, EventArgs.Empty);
}
