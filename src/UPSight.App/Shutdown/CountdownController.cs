// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using Avalonia.Threading;
using UPSight.App.Tray;
using UPSight.App.ViewModels;
using UPSight.App.Views;
using UPSight.Core.Monitoring;

namespace UPSight.App.Shutdown;

/// <summary>
/// Shows the countdown window while <see cref="ShutdownViewModel.IsCountingDown"/>, and ticks the
/// countdown once a second meanwhile.
/// </summary>
internal sealed class CountdownController : IDisposable
{
    private readonly ShutdownViewModel _viewModel;
    private readonly DispatcherTimer _timer;
    private CountdownWindow? _window;

    public CountdownController(ShutdownViewModel viewModel)
    {
        _viewModel = viewModel;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTick;
        _viewModel.PropertyChanged += OnViewModelChanged;
    }

    public void Dispose()
    {
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _timer.Stop();
        _window?.CloseNow();
    }

    private void OnTick(object? sender, EventArgs e) => _viewModel.Tick();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ShutdownViewModel.IsCountingDown))
        {
            return;
        }

        if (_viewModel.IsCountingDown)
        {
            _window ??= new CountdownWindow { DataContext = _viewModel, Icon = StateIcons.For(UpsState.OnBattery) };
            _window.Show();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _window?.CloseNow();
            _window = null;
        }
    }
}
