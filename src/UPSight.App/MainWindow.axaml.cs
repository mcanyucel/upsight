// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;

namespace UPSight.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SettingsTab.AboutRequested += (_, _) => AboutRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The user asks for the About window.</summary>
    public event EventHandler? AboutRequested;
}
