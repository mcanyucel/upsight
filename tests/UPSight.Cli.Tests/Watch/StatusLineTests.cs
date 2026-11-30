// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Cli.Watch;
using UPSight.Core.Protocol;

namespace UPSight.Cli.Tests.Watch;

public sealed class StatusLineTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 30, 11, 42, 5, TimeSpan.FromHours(3));

    // The reference unit on mains (captured with `upsight probe` on 2026-11-27).
    private const string OnMains = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";

    // The same unit as it should look on battery: b7 set, no input. Made up, not captured yet.
    private const string OnBattery = "(000.0 000.0 220.0 014 00.0 25.9 29.0 10001000\r";

    [Fact]
    public void Formats_a_reading_on_mains()
    {
        WatchLine line = StatusLine.ForStatus(At, Parse(OnMains), previous: null);

        Assert.Equal("11:42:05  227.0V  227.0V   12%  49.9Hz    27.1V   29.0C  on mains", line.ToString());
        Assert.Equal("on mains", line.Highlighted);
        Assert.Equal(Severity.Ok, line.Severity);
    }

    [Fact]
    public void Header_lines_up_with_the_values()
    {
        WatchLine line = StatusLine.ForStatus(At, Parse(OnMains), previous: null);

        Assert.Equal(line.Plain.Length, StatusLine.Header.IndexOf("state", StringComparison.Ordinal));
    }

    [Fact]
    public void The_first_reading_has_no_note_even_on_battery()
    {
        WatchLine line = StatusLine.ForStatus(At, Parse(OnBattery), previous: null);

        Assert.Equal("ON BATTERY", line.Highlighted);
        Assert.Equal(Severity.Warning, line.Severity);
    }

    [Fact]
    public void Notes_when_mains_is_lost_and_when_it_comes_back()
    {
        WatchLine lost = StatusLine.ForStatus(At, Parse(OnBattery), previous: UpsStatusFlags.StandbyType);
        WatchLine back = StatusLine.ForStatus(At, Parse(OnMains), previous: UpsStatusFlags.StandbyType | UpsStatusFlags.UtilityFail);

        Assert.Equal("ON BATTERY  <- mains lost", lost.Highlighted);
        Assert.Equal("on mains  <- mains back", back.Highlighted);
    }

    [Fact]
    public void No_note_when_nothing_changed()
    {
        WatchLine line = StatusLine.ForStatus(At, Parse(OnBattery), previous: UpsStatusFlags.StandbyType | UpsStatusFlags.UtilityFail);

        Assert.Equal("ON BATTERY", line.Highlighted);
    }

    [Fact]
    public void Joins_several_notes()
    {
        UpsStatus status = Parse("(000.0 000.0 220.0 014 00.0 22.1 29.0 11001000");

        WatchLine line = StatusLine.ForStatus(At, status, previous: UpsStatusFlags.StandbyType, recovered: true);

        Assert.Equal("LOW BATTERY  <- UPS answering again, mains lost, battery low", line.Highlighted);
        Assert.Equal(Severity.Error, line.Severity);
    }

    [Theory]
    [InlineData("00001000", "on mains", nameof(Severity.Ok))]
    [InlineData("00101000", "on mains, AVR", nameof(Severity.Notice))]
    [InlineData("01001000", "on mains, battery low", nameof(Severity.Warning))]
    [InlineData("10001000", "ON BATTERY", nameof(Severity.Warning))]
    [InlineData("10101000", "ON BATTERY", nameof(Severity.Warning))]
    [InlineData("10001100", "self-test", nameof(Severity.Notice))]
    [InlineData("11001000", "LOW BATTERY", nameof(Severity.Error))]
    [InlineData("10001010", "SHUTDOWN", nameof(Severity.Error))]
    [InlineData("00011000", "UPS FAULT", nameof(Severity.Error))]
    [InlineData("11011010", "UPS FAULT", nameof(Severity.Error))]
    public void Picks_the_worst_state(string bits, string state, string severity)
    {
        WatchLine line = StatusLine.ForStatus(At, Parse($"(227.0 000.0 227.0 012 49.9 27.1 29.0 {bits}"), previous: null);

        Assert.Equal(state, line.Highlighted);
        Assert.Equal(Enum.Parse<Severity>(severity), line.Severity);
    }

    [Fact]
    public void Shows_blank_fields_as_dashes()
    {
        WatchLine line = StatusLine.ForStatus(At, Parse("(227.0 000.0 227.0 --- 49.9 . 29.0 00001000"), previous: null);

        Assert.Contains("  --  ", line.Plain, StringComparison.Ordinal);
        Assert.Equal(StatusLine.Header.IndexOf("state", StringComparison.Ordinal), line.Plain.Length);
    }

    [Fact]
    public void Uses_a_dot_for_decimals_in_every_language()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            WatchLine line = StatusLine.ForStatus(At, Parse(OnMains), previous: null);

            Assert.Contains("227.0V", line.Plain, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void An_error_line_is_highlighted_in_full()
    {
        WatchLine line = StatusLine.ForError(At, "The UPS did not answer the Status query within 3 s.");

        Assert.Equal(string.Empty, line.Plain);
        Assert.Equal("11:42:05  error: The UPS did not answer the Status query within 3 s.", line.Highlighted);
        Assert.Equal(Severity.Error, line.Severity);
    }

    private static UpsStatus Parse(string reply)
    {
        Assert.True(StatusParser.TryParse(reply, out UpsStatus? status));
        return status;
    }
}
