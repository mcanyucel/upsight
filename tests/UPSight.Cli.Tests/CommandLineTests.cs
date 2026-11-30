// SPDX-License-Identifier: GPL-3.0-or-later

using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Runtime.Versioning;

namespace UPSight.Cli.Tests;

// Only parses command lines; nothing here opens a device.
[SupportedOSPlatform("windows")]
public sealed class CommandLineTests
{
    [Fact]
    public void Watch_reads_every_2_seconds_by_default()
    {
        ParseResult result = Commands.CreateRoot().Parse("watch");

        Assert.Empty(result.Errors);
        Assert.Equal(2.0, result.GetValue<double>("--interval"));
    }

    [Theory]
    [InlineData("watch --interval 5", 5.0)]
    [InlineData("watch -i 0.5", 0.5)]
    [InlineData("watch -i 3600", 3600.0)]
    public void Watch_accepts_an_interval(string commandLine, double seconds)
    {
        ParseResult result = Commands.CreateRoot().Parse(commandLine);

        Assert.Empty(result.Errors);
        Assert.Equal(seconds, result.GetValue<double>("--interval"));
    }

    [Fact]
    public void Watch_reads_a_dot_as_the_decimal_point_in_every_language()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // In Turkish, "." groups thousands, so a culture-aware parser reads "0.5" as 5.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            ParseResult result = Commands.CreateRoot().Parse("watch -i 0.5");

            Assert.Empty(result.Errors);
            Assert.Equal(0.5, result.GetValue<double>("--interval"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("watch -i abc")]
    [InlineData("watch -i 0.1")]
    [InlineData("watch -i 5000")]
    [InlineData("watch -i NaN")]
    [InlineData("watch -i 0,5")]
    public void Watch_rejects_a_bad_interval(string commandLine)
    {
        ParseResult result = Commands.CreateRoot().Parse(commandLine);

        ParseError error = Assert.Single(result.Errors);
        Assert.StartsWith("--interval must be", error.Message, StringComparison.Ordinal);
    }
}
