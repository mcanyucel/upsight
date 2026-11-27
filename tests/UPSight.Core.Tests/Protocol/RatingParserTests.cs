// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Protocol;

namespace UPSight.Core.Tests.Protocol;

public sealed class RatingParserTests
{
    // Captured from the reference UPS on 2026-11-27, byte for byte (ends with "\r"):
    // only the nominal battery voltage is filled in.
    private const string ReferenceReply = "#   .   .  24.00   . \r";

    [Fact]
    public void Parses_the_reference_reply()
    {
        Assert.True(RatingParser.TryParse(ReferenceReply, out UpsRating? rating));

        Assert.Null(rating.RatedVoltage);
        Assert.Null(rating.RatedCurrent);
        Assert.Equal(24.0, rating.NominalBatteryVoltage);
        Assert.Null(rating.RatedFrequency);
        Assert.Equal(ReferenceReply, rating.Raw);
    }

    [Fact]
    public void Parses_a_fully_filled_reply()
    {
        Assert.True(RatingParser.TryParse("#220.0 004 24.00 50.0\r", out UpsRating? rating));

        Assert.Equal(220.0, rating.RatedVoltage);
        Assert.Equal(4.0, rating.RatedCurrent);
        Assert.Equal(24.0, rating.NominalBatteryVoltage);
        Assert.Equal(50.0, rating.RatedFrequency);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#220.0 004 24.00")]                                 // a field is missing
    [InlineData("(222.0 000.0 222.0 015 50.0 27.5 29.0 00001000")]   // a status reply
    public void Rejects_replies_that_are_not_rating(string? reply)
    {
        Assert.False(RatingParser.TryParse(reply, out UpsRating? rating));
        Assert.Null(rating);
    }
}
