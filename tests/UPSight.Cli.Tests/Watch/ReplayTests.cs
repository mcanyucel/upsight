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

    // Each line starts with the time it was shown (HH:mm:ss), which can differ between the runs.
    private static List<string> WithoutTime(List<WatchLine> lines) => [.. lines.Select(line => line.ToString()[8..])];
}
