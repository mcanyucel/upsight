// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using UPSight.Core.Protocol;

namespace UPSight.Core.Tests.Protocol;

public sealed class StatusParserTests
{
    // Captured from the reference UPS (Makelsan Lion 1500 VA, firmware V3.8) on 2026-11-27:
    // mains present, battery full, about 15 % load.
    private const string ReferenceReply = "(222.0 000.0 222.0 015 50.0 27.5 29.0 00001000";

    [Fact]
    public void Parses_the_reference_reply()
    {
        Assert.True(StatusParser.TryParse(ReferenceReply, out UpsStatus? status));

        Assert.Equal(222.0, status.InputVoltage);
        Assert.Equal(0.0, status.InputFaultVoltage);
        Assert.Equal(222.0, status.OutputVoltage);
        Assert.Equal(15, status.LoadPercent);
        Assert.Equal(50.0, status.InputFrequency);
        Assert.Equal(27.5, status.BatteryVoltage);
        Assert.Equal(29.0, status.Temperature);
        Assert.Equal(UpsStatusFlags.StandbyType, status.Flags);
        Assert.Equal(ReferenceReply, status.Raw);
    }

    // Captured with `upsight probe` on 2026-11-27, byte for byte: every reply ends with "\r".
    private const string ProbeReply = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";

    [Fact]
    public void Parses_a_reply_exactly_as_the_transport_returns_it()
    {
        Assert.True(StatusParser.TryParse(ProbeReply, out UpsStatus? status));

        Assert.Equal(227.0, status.InputVoltage);
        Assert.Equal(0.0, status.InputFaultVoltage);
        Assert.Equal(227.0, status.OutputVoltage);
        Assert.Equal(12, status.LoadPercent);
        Assert.Equal(49.9, status.InputFrequency);
        Assert.Equal(27.1, status.BatteryVoltage);
        Assert.Equal(29.0, status.Temperature);
        Assert.Equal(UpsStatusFlags.StandbyType, status.Flags);
        Assert.Equal(ProbeReply, status.Raw);   // Raw keeps the "\r"; only parsing ignores it
    }

    [Theory]
    [InlineData("10000000", UpsStatusFlags.UtilityFail)]
    [InlineData("01000000", UpsStatusFlags.BatteryLow)]
    [InlineData("00100000", UpsStatusFlags.BypassOrAvr)]
    [InlineData("00010000", UpsStatusFlags.UpsFailed)]
    [InlineData("00001000", UpsStatusFlags.StandbyType)]
    [InlineData("00000100", UpsStatusFlags.TestInProgress)]
    [InlineData("00000010", UpsStatusFlags.ShutdownActive)]
    [InlineData("00000001", UpsStatusFlags.BeeperOn)]
    [InlineData("11001000", UpsStatusFlags.UtilityFail | UpsStatusFlags.BatteryLow | UpsStatusFlags.StandbyType)]
    [InlineData("00000000", UpsStatusFlags.None)]
    public void Maps_each_status_bit_to_its_flag(string bits, UpsStatusFlags expected)
    {
        Assert.True(StatusParser.TryParse($"(222.0 000.0 222.0 015 50.0 27.5 29.0 {bits}", out UpsStatus? status));
        Assert.Equal(expected, status.Flags);
    }

    [Theory]
    [InlineData(ReferenceReply + "\r")]
    [InlineData(ReferenceReply + "\0\0\0")]
    [InlineData("  " + ReferenceReply + " \r\n")]
    [InlineData("(222.0  000.0 222.0   015 50.0 27.5 29.0  00001000")]
    public void Tolerates_padding_and_extra_spaces(string reply)
    {
        Assert.True(StatusParser.TryParse(reply, out UpsStatus? status));
        Assert.Equal(27.5, status.BatteryVoltage);
        Assert.Equal(UpsStatusFlags.StandbyType, status.Flags);
    }

    [Fact]
    public void Unreadable_numeric_field_becomes_null()
    {
        Assert.True(StatusParser.TryParse("(222.0 000.0 222.0 015 50.0 27.5 --.- 00001000", out UpsStatus? status));
        Assert.Null(status.Temperature);
        Assert.Equal(27.5, status.BatteryVoltage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("NAK")]
    [InlineData("#222.0 000.0 222.0 015 50.0 27.5 29.0 00001000")]   // wrong prefix
    [InlineData("(222.0 000.0 222.0 015 50.0 27.5 00001000")]        // a field is missing
    [InlineData("(222.0 000.0 222.0 015 50.0 27.5 29.0 0000100")]    // 7 status bits
    [InlineData("(222.0 000.0 222.0 015 50.0 27.5 29.0 0000100x")]   // not a bit
    public void Rejects_replies_that_are_not_status(string? reply)
    {
        Assert.False(StatusParser.TryParse(reply, out UpsStatus? status));
        Assert.Null(status);
    }

    [Fact]
    public void Does_not_depend_on_the_pc_locale()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // Turkish uses ',' as the decimal separator: a culture-sensitive parse would misread "27.5".
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.True(StatusParser.TryParse(ReferenceReply, out UpsStatus? status));
            Assert.Equal(27.5, status.BatteryVoltage);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
