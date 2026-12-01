// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Globalization;
using UPSight.App.ViewModels;
using UPSight.Core.Abstractions;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;
using UPSight.Transport.Mock;

namespace UPSight.App.Tests.ViewModels;

// No Avalonia here: the view model only needs a UPS source and a clock.
public sealed class MainWindowViewModelTests
{
    private const string OnBattery = "(000.0 000.0 220.0 014 00.0 26.3 29.0 10001000\r";

    [Fact]
    public void Says_in_the_title_when_the_ups_is_simulated()
    {
        Assert.Equal("UPSight (simulated UPS)", new MainWindowViewModel(new MockUpsSource(), TimeProvider.System).Title);
        Assert.Equal("UPSight", new MainWindowViewModel(new NoUpsSource(), TimeProvider.System).Title);
    }

    [Fact]
    public async Task Shows_why_there_is_no_ups()
    {
        var viewModel = new MainWindowViewModel(new NoUpsSource(), TimeProvider.System);

        await viewModel.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(NoUpsSource.Problem, viewModel.Message);
        Assert.Equal(UpsState.Unknown, viewModel.State);
        Assert.Equal("Connecting...", viewModel.StateText);
    }

    [Fact]
    public async Task Shows_the_first_reading_of_the_simulated_ups_and_stops_when_cancelled()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // flows into the awaits below
        var viewModel = new MainWindowViewModel(new MockUpsSource(), TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Updated))
            {
                stop.Cancel(); // the first reading is in
            }
        };

        await viewModel.RunAsync(stop.Token); // returns quietly when cancelled

        Assert.Equal(UpsState.OnMains, viewModel.State);
        Assert.Equal("On mains", viewModel.StateText);
        Assert.Null(viewModel.Message);
        Assert.Equal("227.0 V", viewModel.Input);
        Assert.Equal("12 %", viewModel.Load);
        Assert.Equal("49.9 Hz", viewModel.Frequency);
        Assert.Equal("27.1 V", viewModel.Battery);
        Assert.Equal("Full", viewModel.BatteryLevelText);
        Assert.Equal("Mock UPS", viewModel.Device);

        // Read once before the status loop, from the I and F replies.
        Assert.Equal("V3.8", viewModel.Firmware);
        Assert.Equal("24.0 V", viewModel.NominalBattery);
        Assert.Equal("(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\\r", viewModel.RawReply);
        Assert.Equal("00001000  (StandbyType)", viewModel.Flags);
        Assert.StartsWith("since ", viewModel.StateSince, StringComparison.Ordinal);
    }

    [Fact]
    public void Shows_ok_charging_on_mains_below_float_and_ok_on_battery()
    {
        var viewModel = new MainWindowViewModel(new MockUpsSource(), TimeProvider.System);
        Assert.True(RatingParser.TryParse("#   .   .  24.00   . \r", out UpsRating? rating));
        viewModel.ApplyRating(rating);

        // Reading 75 of the capture: mains back, battery at 25.4 V and recharging.
        viewModel.Apply(Sample("(000.0 000.0 220.0 026 50.0 25.4 29.0 00001000\r", UpsState.OnMains));
        Assert.Equal("OK, charging", viewModel.BatteryLevelText);

        viewModel.Apply(Sample("(000.0 000.0 220.0 027 00.0 25.0 29.0 10001000\r", UpsState.OnBattery));
        Assert.Equal("OK", viewModel.BatteryLevelText);
    }

    [Fact]
    public void Raises_property_changed_for_the_state_text_too()
    {
        var viewModel = new MainWindowViewModel(new MockUpsSource(), TimeProvider.System);
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        Assert.Contains(nameof(MainWindowViewModel.State), changed);
        Assert.Contains(nameof(MainWindowViewModel.StateText), changed);
        Assert.Equal("On battery", viewModel.StateText);
    }

    [Fact]
    public void A_failed_reading_keeps_the_last_values_and_shows_the_error()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var viewModel = new MainWindowViewModel(new MockUpsSource(), TimeProvider.System);
        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        viewModel.Apply(new UpsSample(DateTimeOffset.UtcNow, null, null, "timed out", UpsState.CommLost, null));

        Assert.Equal("UPS not answering", viewModel.StateText);
        Assert.Equal("timed out", viewModel.Message);
        Assert.Equal("0.0 V", viewModel.Input);
        Assert.Equal("26.3 V", viewModel.Battery);
    }

    [Fact]
    public void Formats_numbers_in_the_users_language()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        var viewModel = new MainWindowViewModel(new MockUpsSource(), TimeProvider.System);

        viewModel.Apply(Sample(OnBattery, UpsState.OnBattery));

        Assert.Equal("26,3 V", viewModel.Battery);
    }

    private static UpsSample Sample(string reply, UpsState state)
    {
        Assert.True(StatusParser.TryParse(reply, out UpsStatus? status));
        return new UpsSample(DateTimeOffset.UtcNow, status, reply, null, state, null);
    }

    private sealed class NoUpsSource : IUpsSource
    {
        public const string Problem = "No UPS found (test).";

        public bool IsSimulated => false;

        public UpsOpenResult OpenFirst() => new(null, 0, Problem);
    }
}
