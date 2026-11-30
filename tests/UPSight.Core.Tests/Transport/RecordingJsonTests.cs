// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using UPSight.Core.Abstractions;
using UPSight.Transport.Mock;

namespace UPSight.Core.Tests.Transport;

public sealed class RecordingJsonTests
{
    private const string DevicePath = @"\\?\hid#vid_0001&pid_0000#7&1a2b&0&0000";

    [Fact]
    public void Writes_the_documented_layout()
    {
        Recording recording = new()
        {
            Device = new UpsDeviceInfo(DevicePath, 0x0001, 0x0000, "MEC0003"),
            Readings =
            [
                new RecordedReading(TimeSpan.Zero, UpsQuery.Info, TimeSpan.FromMilliseconds(41.3), "#V3.8\r", null),
                new RecordedReading(TimeSpan.FromMilliseconds(1000.4), UpsQuery.Status, TimeSpan.FromMilliseconds(3000.5), null, "timed out"),
            ],
            Taken = new DateTimeOffset(2026, 11, 30, 14, 5, 0, TimeSpan.FromHours(3)),
            Upsight = "0.1.0",
            Os = "Microsoft Windows 10.0.26300",
            Runtime = ".NET 11.0.0",
            DevicesFound = 1,
            Interval = TimeSpan.FromSeconds(1),
        };

        // Readable as it is: "+03:00" and the "&" in the path are not escaped, "\r" is.
        string expected = """
            {
              "format": "upsight-dump/1",
              "upsight": "0.1.0",
              "os": "Microsoft Windows 10.0.26300",
              "runtime": ".NET 11.0.0",
              "taken": "2026-11-30T14:05:00+03:00",
              "device": {
                "vid": "0001",
                "pid": "0000",
                "product": "MEC0003",
                "path": "\\\\?\\hid#vid_0001&pid_0000#7&1a2b&0&0000"
              },
              "devicesFound": 1,
              "intervalMs": 1000,
              "readings": [
                {
                  "at": 0,
                  "query": "Info",
                  "ms": 41,
                  "reply": "#V3.8\r"
                },
                {
                  "at": 1000,
                  "query": "Status",
                  "ms": 3001,
                  "error": "timed out"
                }
              ]
            }
            """.ReplaceLineEndings("\n") + "\n";

        Assert.Equal(expected, RecordingJson.Write(recording));
    }

    [Fact]
    public void Writes_unknown_values_as_null()
    {
        Recording recording = new()
        {
            Device = new UpsDeviceInfo("mock://ups", 0x0001, 0x0000, null),
            Readings = [],
            Taken = DateTimeOffset.UnixEpoch,
        };

        using JsonDocument json = JsonDocument.Parse(RecordingJson.Write(recording));
        JsonElement root = json.RootElement;

        Assert.Equal(JsonValueKind.Null, root.GetProperty("upsight").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("devicesFound").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("intervalMs").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("device").GetProperty("product").ValueKind);
        Assert.Equal(0, root.GetProperty("readings").GetArrayLength());
    }

    [Theory]
    [InlineData("Güç Kaynağı")] // Turkish letters
    [InlineData("\u00b0C \u2190")] // degree sign and arrow, which a redirect on Windows would mangle
    [InlineData("\0\x01\x7f")] // control characters, as a broken chip might send
    [InlineData("\ud83d\udd0b")] // a character outside the BMP (a battery emoji), as a surrogate pair
    public void Writes_plain_ascii_that_reads_back_to_the_same_text(string reply)
    {
        Recording recording = new()
        {
            Device = new UpsDeviceInfo("mock://ups", 0x0001, 0x0000, reply),
            Readings = [new RecordedReading(TimeSpan.Zero, UpsQuery.Status, TimeSpan.Zero, reply, null)],
            Taken = DateTimeOffset.UnixEpoch,
        };

        string text = RecordingJson.Write(recording);

        Assert.All(text, c => Assert.InRange(c, '\x0a', '\x7e'));
        using JsonDocument json = JsonDocument.Parse(text);
        Assert.Equal(reply, json.RootElement.GetProperty("device").GetProperty("product").GetString());
        Assert.Equal(reply, json.RootElement.GetProperty("readings")[0].GetProperty("reply").GetString());
    }

    [Fact]
    public void Writes_a_broken_character_instead_of_failing()
    {
        // Half of a surrogate pair is not valid text, but a broken chip could send one.
        Recording recording = new()
        {
            Device = new UpsDeviceInfo("mock://ups", 0x0001, 0x0000, null),
            Readings = [new RecordedReading(TimeSpan.Zero, UpsQuery.Status, TimeSpan.Zero, "(\ud800\r", null)],
            Taken = DateTimeOffset.UnixEpoch,
        };

        using JsonDocument json = JsonDocument.Parse(RecordingJson.Write(recording));

        Assert.Equal("(�\r", json.RootElement.GetProperty("readings")[0].GetProperty("reply").GetString());
    }
}
