// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace UPSight.Transport.Mock;

/// <summary>Saves a <see cref="Recording"/> as JSON, the file format of <c>upsight dump</c>.</summary>
/// <remarks>
/// <para>
/// The layout is written field by field, so it stays the same whatever the property names in
/// C# become. Times are whole milliseconds: <c>at</c> counts from the start, <c>ms</c> is how
/// long the query took. A reading has either <c>reply</c> or <c>error</c>.
/// </para>
/// <para>
/// The text is plain ASCII with <c>\n</c> line ends. Anything else is written as a <c>\uXXXX</c>
/// escape, so the file survives a redirect on Windows (which uses the console's old code page)
/// and still reads back to the same text. The one exception is half of a surrogate pair, which
/// is not valid text: it is written as U+FFFD, the replacement character.
/// </para>
/// </remarks>
public static class RecordingJson
{
    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",

        // Leaves '+', '&', '<' and '\'' readable (as in "+03:00" and device paths). Control
        // characters are still escaped, and AsciiOnly escapes everything outside ASCII.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Returns the recording as JSON text, ending with a line break.</summary>
    public static string Write(Recording recording)
    {
        ArgumentNullException.ThrowIfNull(recording);

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, Options))
        {
            json.WriteStartObject();
            json.WriteString("format", Recording.FormatName);
            json.WriteString("upsight", recording.Upsight);
            json.WriteString("os", recording.Os);
            json.WriteString("runtime", recording.Runtime);
            json.WriteString("taken", recording.Taken.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture));

            json.WriteStartObject("device");
            json.WriteString("vid", recording.Device.VendorId.ToString("X4", CultureInfo.InvariantCulture));
            json.WriteString("pid", recording.Device.ProductId.ToString("X4", CultureInfo.InvariantCulture));
            json.WriteString("product", recording.Device.Product);
            json.WriteString("path", recording.Device.Path);
            json.WriteEndObject();

            WriteNumberOrNull(json, "devicesFound", recording.DevicesFound);
            WriteNumberOrNull(json, "intervalMs", recording.Interval is { } interval ? Milliseconds(interval) : null);

            json.WriteStartArray("readings");
            foreach (RecordedReading reading in recording.Readings)
            {
                json.WriteStartObject();
                json.WriteNumber("at", Milliseconds(reading.At));
                json.WriteString("query", reading.Query.ToString());
                json.WriteNumber("ms", Milliseconds(reading.Took));
                if (reading.Reply is { } reply)
                {
                    json.WriteString("reply", reply);
                }
                else
                {
                    json.WriteString("error", reading.Error ?? string.Empty);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return AsciiOnly(Encoding.UTF8.GetString(buffer.WrittenSpan)) + "\n";
    }

    private static long Milliseconds(TimeSpan time) => (long)Math.Round(time.TotalMilliseconds, MidpointRounding.AwayFromZero);

    private static void WriteNumberOrNull(Utf8JsonWriter json, string name, long? value)
    {
        if (value is { } number)
        {
            json.WriteNumber(name, number);
        }
        else
        {
            json.WriteNull(name);
        }
    }

    // Outside strings, JSON is plain ASCII already. So any other character is inside a string,
    // where a \uXXXX escape means exactly the same character.
    private static string AsciiOnly(string json)
    {
        var ascii = new StringBuilder(json.Length);
        foreach (char c in json)
        {
            if (c <= '\x7E')
            {
                ascii.Append(c);
            }
            else
            {
                ascii.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
            }
        }

        return ascii.ToString();
    }
}
