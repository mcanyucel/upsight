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

        Assert.Equal("(\ufffd\r", json.RootElement.GetProperty("readings")[0].GetProperty("reply").GetString());
    }
    [Fact]
    public void Reads_back_what_it_writes()
    {
        Recording written = new()
        {
            Device = new UpsDeviceInfo(DevicePath, 0x0001, 0x0000, "G\u00fc\u00e7"),
            Readings =
            [
                new RecordedReading(TimeSpan.FromMilliseconds(3), UpsQuery.Info, TimeSpan.FromMilliseconds(41), "#V3.8\r", null),
                new RecordedReading(TimeSpan.FromMilliseconds(50), UpsQuery.Rating, TimeSpan.FromMilliseconds(40), "#   .   .  24.00   . \r", null),
                new RecordedReading(TimeSpan.FromMilliseconds(1000), UpsQuery.Status, TimeSpan.FromMilliseconds(3001), null, "timed out"),
            ],
            Taken = new DateTimeOffset(2026, 11, 30, 14, 5, 0, TimeSpan.FromHours(3)),
            Upsight = "0.1.0+abc",
            Os = "Microsoft Windows 10.0.26300",
            Runtime = ".NET 11.0.0",
            DevicesFound = 2,
            Interval = TimeSpan.FromSeconds(5),
        };

        Recording read = RecordingJson.Read(RecordingJson.Write(written));

        // Readings is a list, so compare it on its own; the rest compares as a record.
        Assert.Equal(written.Readings, read.Readings);
        Assert.Equal(written with { Readings = [] }, read with { Readings = [] });
    }

    [Fact]
    public void Reads_a_hand_edited_file_with_comments_and_fields_it_does_not_know()
    {
        string json = """
            {
              // A test case typed by hand.
              "format": "upsight-dump/1",
              "comment": "from a forum post",
              "taken": "2026-11-30T14:05:00+03:00",
              "device": { "vid": "0001", "pid": "0000", "path": "mock://forum" },
              "readings": [
                { "at": 0, "query": "Status", "ms": 0, "reply": "(227.0 000.0 227.0 012 49.9 27.1 29.0 00001000\r" },
              ],
            }
            """;

        Recording read = RecordingJson.Read(json);

        Assert.Equal("mock://forum", read.Device.Path);
        Assert.Null(read.Device.Product);
        Assert.Null(read.Upsight);
        Assert.Null(read.Interval);
        Assert.Equal(UpsQuery.Status, Assert.Single(read.Readings).Query);
    }

    [Theory]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "the file: expected an object, got a list")]
    [InlineData("""{"format":"upsight-dump/2"}""", "format: this version of UPSight reads \"upsight-dump/1\" (got \"upsight-dump/2\")")]
    [InlineData("""{"format":"upsight-dump/1","taken":"2026-11-30T14:05:00+03:00","readings":[]}""", "device: missing")]
    [InlineData(Start + """ "vid":"1","pid":"0000","path":"p"},"readings":[]}""", "device.vid: expected four hex digits")]
    [InlineData(Start + Device + """ "readings":{}}""", "readings: expected a list, got an object")]
    [InlineData(Start + Device + """ "readings":[{"at":0,"query":"Beeper","ms":0,"reply":"x"}]}""", "readings[0].query: expected one of Status, Info, Rating (got \"Beeper\")")]
    [InlineData(Start + Device + """ "readings":[{"at":0,"query":"0","ms":0,"reply":"x"}]}""", "readings[0].query: expected one of")]
    [InlineData(Start + Device + """ "readings":[{"at":0,"query":"status","ms":0,"reply":"x"}]}""", "readings[0].query: expected one of")]
    [InlineData(Start + Device + """ "readings":[{"at":0,"query":"Status","ms":0}]}""", "readings[0]: needs exactly one of \"reply\" and \"error\"")]
    [InlineData(Start + Device + """ "readings":[{"at":0,"query":"Status","ms":0,"reply":"x","error":"y"}]}""", "readings[0]: needs exactly one")]
    [InlineData(Start + Device + """ "readings":[{"at":-1,"query":"Status","ms":0,"reply":"x"}]}""", "readings[0].at: expected a whole number of 0 or more, got -1")]
    [InlineData(Start + Device + """ "readings":[{"at":1.5,"query":"Status","ms":0,"reply":"x"}]}""", "readings[0].at: expected a whole number")]
    [InlineData(Start + Device + """ "readings":[{"at":0,"query":"Status","ms":0,"reply":5}]}""", "readings[0].reply: expected text, got a number")]
    public void Rejects_a_broken_file_and_names_the_field(string json, string message)
    {
        FormatException ex = Assert.Throws<FormatException>(() => RecordingJson.Read(json));

        Assert.StartsWith(message, ex.Message, StringComparison.Ordinal);
    }

    private const string Start = """{"format":"upsight-dump/1","taken":"2026-11-30T14:05:00+03:00","device":{""";

    private const string Device = """ "vid":"0001","pid":"0000","path":"p"},""";
}
