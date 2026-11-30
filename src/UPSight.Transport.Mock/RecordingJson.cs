// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>Saves and reads a <see cref="Recording"/> as JSON, the file format of <c>upsight dump</c>.</summary>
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

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly string[] QueryNames = Enum.GetNames<UpsQuery>();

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

    /// <summary>Reads a recording back from JSON text made by <see cref="Write"/>.</summary>
    /// <remarks>
    /// Fields it does not know are ignored, so a newer UPSight can add some. Comments and trailing
    /// commas are allowed, for hand-edited test files.
    /// </remarks>
    /// <exception cref="FormatException">
    /// The text is not a recording. The message names the field, such as <c>readings[3].query</c>.
    /// </exception>
    public static Recording Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, ReadOptions);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"not valid JSON: {ex.Message}", ex);
        }

        using (document)
        {
            JsonElement root = RequireObject(document.RootElement, "the file");

            string format = RequiredString(root, "format", "format");
            if (format != Recording.FormatName)
            {
                throw Problem("format", $"this version of UPSight reads \"{Recording.FormatName}\" (got \"{format}\")");
            }

            JsonElement device = RequireObject(Required(root, "device", "device"), "device");
            string taken = RequiredString(root, "taken", "taken");
            long? interval = OptionalWholeNumber(root, "intervalMs", "intervalMs");
            long? devicesFound = OptionalWholeNumber(root, "devicesFound", "devicesFound");

            return new Recording
            {
                Device = new UpsDeviceInfo(
                    RequiredString(device, "path", "device.path"),
                    UsbId(device, "vid", "device.vid"),
                    UsbId(device, "pid", "device.pid"),
                    OptionalString(device, "product", "device.product")),
                Readings = ReadReadings(Required(root, "readings", "readings")),
                Taken = DateTimeOffset.TryParse(taken, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset time)
                    ? time
                    : throw Problem("taken", $"expected a date and time such as 2026-11-30T14:05:00+03:00 (got \"{taken}\")"),
                Upsight = OptionalString(root, "upsight", "upsight"),
                Os = OptionalString(root, "os", "os"),
                Runtime = OptionalString(root, "runtime", "runtime"),
                DevicesFound = devicesFound is { } found
                    ? (found <= int.MaxValue ? (int)found : throw Problem("devicesFound", "too large"))
                    : null,
                Interval = interval is { } ms ? TimeSpan.FromMilliseconds(ms) : null,
            };
        }
    }

    private static List<RecordedReading> ReadReadings(JsonElement array)
    {
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw Problem("readings", $"expected a list, got {Kind(array)}");
        }

        List<RecordedReading> readings = [];
        foreach ((int index, JsonElement element) in array.EnumerateArray().Index())
        {
            string path = $"readings[{index}]";
            JsonElement reading = RequireObject(element, path);

            // Matched by name only: a number here must not become a query (see UpsQuery).
            string query = RequiredString(reading, "query", $"{path}.query");
            if (!QueryNames.Contains(query, StringComparer.Ordinal))
            {
                throw Problem($"{path}.query", $"expected one of {string.Join(", ", QueryNames)} (got \"{query}\")");
            }

            string? reply = OptionalString(reading, "reply", $"{path}.reply");
            string? error = OptionalString(reading, "error", $"{path}.error");
            if ((reply is null) == (error is null))
            {
                throw Problem(path, "needs exactly one of \"reply\" and \"error\"");
            }

            readings.Add(new RecordedReading(
                TimeSpan.FromMilliseconds(RequiredWholeNumber(reading, "at", $"{path}.at")),
                Enum.Parse<UpsQuery>(query),
                TimeSpan.FromMilliseconds(RequiredWholeNumber(reading, "ms", $"{path}.ms")),
                reply,
                error));
        }

        return readings;
    }

    private static FormatException Problem(string path, string problem) => new($"{path}: {problem}");

    private static string Kind(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "a list",
        JsonValueKind.String => "text",
        JsonValueKind.Number => "a number",
        JsonValueKind.True or JsonValueKind.False => "true/false",
        _ => "null",
    };

    private static JsonElement RequireObject(JsonElement value, string path) =>
        value.ValueKind == JsonValueKind.Object ? value : throw Problem(path, $"expected an object, got {Kind(value)}");

    private static JsonElement Required(JsonElement parent, string name, string path) =>
        parent.TryGetProperty(name, out JsonElement value) ? value : throw Problem(path, "missing");

    private static string RequiredString(JsonElement parent, string name, string path) =>
        OptionalString(parent, name, path) ?? throw Problem(path, "missing");

    private static string? OptionalString(JsonElement parent, string name, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : throw Problem(path, $"expected text, got {Kind(value)}");
    }

    private static long RequiredWholeNumber(JsonElement parent, string name, string path) =>
        OptionalWholeNumber(parent, name, path) ?? throw Problem(path, "missing");

    private static long? OptionalWholeNumber(JsonElement parent, string name, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number) && number >= 0
            ? number
            : throw Problem(path, $"expected a whole number of 0 or more, got {value.GetRawText()}");
    }

    // Four hex digits, as written: "0001".
    private static ushort UsbId(JsonElement parent, string name, string path)
    {
        string text = RequiredString(parent, name, path);
        return text.Length == 4 && ushort.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort id)
            ? id
            : throw Problem(path, $"expected four hex digits such as 0001 (got \"{text}\")");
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
