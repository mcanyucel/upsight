// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Cli.Dump;
using UPSight.Cli.Watch;
using UPSight.Transport.Mock;

namespace UPSight.Cli.Tests.Watch;

// A dump file, read back and replayed, must show exactly what watching the UPS directly showed.
public sealed class ReplayTests
{
    private const int Readings = 18; // the whole power cut and a few readings after it

    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(1);

    [Fact]
    public async Task Replaying_a_dump_shows_the_same_lines_as_watching_directly()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;

        // Dump the simulated UPS and turn it into the file text, as 'upsight dump --mock' does.
        await using var recorder = new RecordingTransport(PowerCutScenario.Create());
        await DumpRunner.RunAsync(recorder, Readings, Fast, ct);
        string file = RecordingJson.Write(new Recording
        {
            Device = recorder.Device,
            Readings = recorder.Readings,
            Taken = DateTimeOffset.Now,
            Interval = Fast,
        });

        List<WatchLine> direct = [];
        await using (MockTransport ups = PowerCutScenario.Create())
        {
            await WatchLoop.RunAsync(ups, Fast, direct.Add, Readings, ct);
        }

        List<WatchLine> replayed = [];
        await using (MockTransport ups = MockTransport.FromRecording(RecordingJson.Read(file)))
        {
            await WatchLoop.RunAsync(ups, Fast, replayed.Add, Readings, ct);
        }

        Assert.Equal(Readings, direct.Count);
        Assert.Equal(WithoutTime(direct), WithoutTime(replayed));
    }

    [Fact]
    public async Task Replaying_the_reference_unplug_capture_notes_mains_lost_and_mains_back()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string path = Path.Combine(AppContext.BaseDirectory, "recordings", "reference-unplug-2026-11-30.json");

        List<WatchLine> lines = [];
        await using (MockTransport ups = MockTransport.FromRecording(RecordingJson.Read(File.ReadAllText(path))))
        {
            await WatchLoop.RunAsync(ups, Fast, lines.Add, 120, ct);
        }

        // Mains pulled before reading 27 and back at reading 75. Reading 75 still shows input 000.0,
        // so "mains back" must come from the flag, not from the input voltage.
        Assert.Equal(
        [
            .. Enumerable.Repeat("on mains", 27),
            "ON BATTERY  <- mains lost",
            .. Enumerable.Repeat("ON BATTERY", 47),
            "on mains  <- mains back",
            .. Enumerable.Repeat("on mains", 44),
        ],
        lines.Select(line => line.Highlighted));
        Assert.All(lines, line => Assert.NotEqual(Severity.Error, line.Severity));
    }

    // Each line starts with the time it was shown (HH:mm:ss), which can differ between the runs.
    private static List<string> WithoutTime(List<WatchLine> lines) => [.. lines.Select(line => line.ToString()[8..])];
}
