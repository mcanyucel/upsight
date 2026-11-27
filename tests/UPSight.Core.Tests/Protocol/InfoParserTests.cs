// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Protocol;

namespace UPSight.Core.Tests.Protocol;

public sealed class InfoParserTests
{
    // Captured from the reference UPS on 2026-11-27, byte for byte (ends with "\r"): company and
    // model blank, firmware V3.8. Built column by column so the spaces are countable:
    // company(15) model(10) version(10).
    private static readonly string ReferenceReply =
        "#" + new string(' ', 15) + " " + new string(' ', 10) + " " + "V3.8      " + "\r";

    [Fact]
    public void Parses_the_reference_reply()
    {
        Assert.True(InfoParser.TryParse(ReferenceReply, out UpsInfo? info));

        Assert.Null(info.Manufacturer);
        Assert.Null(info.Model);
        Assert.Equal("V3.8", info.FirmwareVersion);
        Assert.Equal(ReferenceReply, info.Raw);
    }

    [Fact]
    public void Keeps_spaces_inside_a_column()
    {
        // {value,-15} pads the value with spaces on the right to 15 characters.
        string reply = $"#{"ACME POWER",-15} {"LION 1500",-10} {"V2.1",-10}";

        Assert.True(InfoParser.TryParse(reply, out UpsInfo? info));

        Assert.Equal("ACME POWER", info.Manufacturer);
        Assert.Equal("LION 1500", info.Model);
        Assert.Equal("V2.1", info.FirmwareVersion);
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\0\0")]
    public void Tolerates_trailing_padding(string padding)
    {
        Assert.True(InfoParser.TryParse(ReferenceReply + padding, out UpsInfo? info));
        Assert.Equal("V3.8", info.FirmwareVersion);
    }

    [Fact]
    public void Tolerates_a_reply_cut_short()
    {
        Assert.True(InfoParser.TryParse("#ACME", out UpsInfo? info));

        Assert.Equal("ACME", info.Manufacturer);
        Assert.Null(info.Model);
        Assert.Null(info.FirmwareVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("(222.0 000.0 222.0 015 50.0 27.5 29.0 00001000")]   // a status reply
    public void Rejects_replies_that_are_not_info(string? reply)
    {
        Assert.False(InfoParser.TryParse(reply, out UpsInfo? info));
        Assert.Null(info);
    }
}
