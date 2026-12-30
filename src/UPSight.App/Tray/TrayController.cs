// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using UPSight.App.ViewModels;

namespace UPSight.App.Tray;

/// <summary>
/// The tray icon: its picture and tooltip follow the UPS state, a click opens the window, and its
/// menu has Open, Pause notifications, About and Quit. It also keeps the window's icon in step.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private readonly MainWindowViewModel _viewModel;
    private readonly Window _window;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _pauseItem;

    /// <param name="app">The application the icon belongs to.</param>
    /// <param name="viewModel">The source of the state.</param>
    /// <param name="window">The main window, whose icon follows the state too.</param>
    /// <param name="open">Shows the main window.</param>
    /// <param name="about">Shows the About window.</param>
    /// <param name="quit">Quits the app.</param>
    public TrayController(Application app, MainWindowViewModel viewModel, Window window, Action open, Action about, Action quit)
    {
        _viewModel = viewModel;
        _window = window;

        NativeMenuItem openItem = new("Open UPSight");
        openItem.Click += (_, _) => open();
        _pauseItem = new NativeMenuItem("Pause notifications")
        {
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = _viewModel.NotificationsPaused, // saved in the settings
        };
        _pauseItem.Click += (_, _) => _viewModel.NotificationsPaused = !_viewModel.NotificationsPaused;
        NativeMenuItem aboutItem = new("About and updates...");
        aboutItem.Click += (_, _) => about();
        NativeMenuItem quitItem = new("Quit");
        quitItem.Click += (_, _) => quit();

        _icon = new TrayIcon
        {
            Menu = [openItem, _pauseItem, new NativeMenuItemSeparator(), aboutItem, quitItem],
        };
        _icon.Clicked += (_, _) => open();
        TrayIcon.SetIcons(app, [_icon]);

        Update();
        _viewModel.PropertyChanged += OnViewModelChanged;
    }

    public void Dispose()
    {
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _icon.IsVisible = false; // otherwise Windows may show a dead icon until the mouse passes over it
        _icon.Dispose();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.State) or nameof(MainWindowViewModel.BatteryLevelText))
        {
            Update();
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.NotificationsPaused))
        {
            _pauseItem.IsChecked = _viewModel.NotificationsPaused; // also when changed in the Settings tab
        }
    }

    private void Update()
    {
        WindowIcon icon = StateIcons.For(_viewModel.State);
        _icon.Icon = icon;
        _window.Icon = icon;

        string battery = _viewModel.BatteryLevelText;
        _icon.ToolTipText = battery == "-"
            ? $"UPSight: {_viewModel.StateText}"
            : $"UPSight: {_viewModel.StateText}, battery {battery}";
    }
}
