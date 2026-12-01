// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Cli.Watch;
using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Cli.Tests.Watch;

public sealed class WatchLoopTests
{
    private const string OnMains = "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r";
    private const string OnBattery = "(000.0 000.0 220.0 014 00.0 25.9 29.0 10001000\r";

    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(1);

    [Fact]
    public async Task Writes_one_line_per_reading_and_notes_changes()
    {
        await using var ups = new MockTransport()
            .Reply(UpsQuery.Status, OnMains)
            .Reply(UpsQuery.Status, OnBattery);

        List<WatchLine> lines = await RunAsync(ups, readings: 3);

        Assert.Equal(["on mains", "ON BATTERY  <- mains lost", "ON BATTERY"], Summary(lines));
    }

    [Fact]
    public async Task Keeps_going_after_an_error_and_notes_the_recovery()
    {
        await using var ups = new MockTransport()
            .Reply(UpsQuery.Status, OnMains)
            .Fail(UpsQuery.Status, "unplugged")
            .Reply(UpsQuery.Status, OnBattery);

        List<WatchLine> lines = await RunAsync(ups, readings: 3);

        // The mains failed during the error, and the change is still noticed afterwards.
        Assert.Equal(["on mains", "error", "ON BATTERY  <- UPS answering again, mains lost"], Summary(lines));
        Assert.EndsWith("  error: unplugged", lines[1].Highlighted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shows_an_unreadable_reply_as_an_error_with_the_raw_text()
    {
        await using var ups = new MockTransport().Reply(UpsQuery.Status, "#garbage\r");

        List<WatchLine> lines = await RunAsync(ups, readings: 1);

        Assert.Equal(Severity.Error, lines[0].Severity);
        // The "\r" at the end of the reply is shown escaped, as the two characters \ and r.
        Assert.EndsWith("error: not a valid status reply: \"#garbage\\r\"", lines[0].Highlighted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_only_the_status()
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();

        await RunAsync(ups, readings: 3);

        Assert.Equal([UpsQuery.Status, UpsQuery.Status, UpsQuery.Status], ups.Received);
    }

    [Fact]
    public async Task Plays_the_power_cut_scenario_then_stays_on_mains()
    {
        await using MockTransport ups = PowerCutScenario.Create();

        List<WatchLine> lines = await RunAsync(ups, readings: 18);

        Assert.Equal(
        [
            "on mains",
            "on mains",
            "on mains",
            "ON BATTERY  <- mains lost",
            "ON BATTERY",
            "ON BATTERY",
            "error",
            "ON BATTERY  <- UPS answering again",
            "ON BATTERY",
            "LOW BATTERY  <- battery low",
            "LOW BATTERY",
            "on mains  <- mains back, battery no longer low",
            "on mains, AVR  <- AVR on",
            "on mains, AVR",
            "on mains  <- AVR off",
            "on mains",
            "on mains",
            "on mains",
        ],
        Summary(lines));
    }

    [Fact]
    public async Task Stops_quietly_when_cancelled_before_the_first_reading()
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        List<WatchLine> lines = [];
        await WatchLoop.RunAsync(ups, Fast, lines.Add, count: null, cancelled.Token);

        Assert.Empty(lines);
    }

    [Fact]
    public async Task Stops_by_itself_after_the_given_number_of_readings()
    {
        await using MockTransport ups = MockTransport.ReferenceUnit();

        List<WatchLine> lines = [];
        await WatchLoop.RunAsync(ups, Fast, lines.Add, count: 2, TestContext.Current.CancellationToken);

        Assert.Equal(["on mains", "on mains"], Summary(lines));
        Assert.Equal(2, ups.Received.Count);
    }

    // Runs the loop until it has written the given number of lines, like pressing Ctrl+C then.
    private static async Task<List<WatchLine>> RunAsync(IUpsTransport ups, int readings)
    {
        List<WatchLine> lines = [];
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(10)); // a safety net, so a bug fails the test instead of hanging it

        await WatchLoop.RunAsync(
            ups,
            Fast,
            line =>
            {
                lines.Add(line);
                if (lines.Count == readings)
                {
                    stop.Cancel();
                }
            },
            count: null,
            stop.Token);

        Assert.Equal(readings, lines.Count);
        return lines;
    }

    // The coloured part of each line; error lines (which start with the time) become "error".
    private static List<string> Summary(List<WatchLine> lines) =>
        [.. lines.Select(line => line.Plain.Length == 0 ? "error" : line.Highlighted)];
}
