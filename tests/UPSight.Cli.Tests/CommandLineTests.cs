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
    [InlineData("dump -i 0.1")]
    public void Rejects_a_bad_interval(string commandLine)
    {
        ParseResult result = Commands.CreateRoot().Parse(commandLine);

        ParseError error = Assert.Single(result.Errors);
        Assert.StartsWith("--interval must be", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dump_takes_10_readings_1_second_apart_by_default()
    {
        ParseResult result = Commands.CreateRoot().Parse("dump");

        Assert.Empty(result.Errors);
        Assert.Equal(10, result.GetValue<int>("--count"));
        Assert.Equal(1.0, result.GetValue<double>("--interval"));
    }

    [Theory]
    [InlineData("dump -n 1", 1)]
    [InlineData("dump --count 1000", 1000)]
    public void Dump_accepts_a_count(string commandLine, int count)
    {
        ParseResult result = Commands.CreateRoot().Parse(commandLine);

        Assert.Empty(result.Errors);
        Assert.Equal(count, result.GetValue<int>("--count"));
    }

    [Theory]
    [InlineData("dump -n 0")]
    [InlineData("dump -n 1001")]
    [InlineData("dump -n abc")]
    [InlineData("dump -n 2.5")]
    [InlineData("dump -n +5")]
    public void Dump_rejects_a_bad_count(string commandLine)
    {
        ParseResult result = Commands.CreateRoot().Parse(commandLine);

        ParseError error = Assert.Single(result.Errors);
        Assert.StartsWith("--count must be", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Watch_takes_a_dump_file_to_replay()
    {
        ParseResult result = Commands.CreateRoot().Parse("watch --replay dump.json");

        Assert.Empty(result.Errors);
        Assert.Equal("dump.json", result.GetValue<string>("--replay"));
    }

    [Fact]
    public void Watch_does_not_take_both_mock_and_replay()
    {
        ParseResult result = Commands.CreateRoot().Parse("watch --mock --replay dump.json");

        ParseError error = Assert.Single(result.Errors);
        Assert.Equal("Use either --mock or --replay, not both.", error.Message);
    }
}
