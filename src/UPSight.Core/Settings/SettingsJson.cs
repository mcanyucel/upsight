// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers;
using System.Text;
using System.Text.Json;
using UPSight.Core.History;

namespace UPSight.Core.Settings;

/// <summary>Settings read from a file, and what was wrong in it.</summary>
/// <param name="Settings">The settings; every value that was missing or wrong has its default.</param>
/// <param name="Problems">One line per wrong value, such as <c>pollIntervalSeconds: ...</c>. Empty when all is well.</param>
public sealed record SettingsReadResult(AppSettings Settings, IReadOnlyList<string> Problems);

/// <summary>Saves and reads <see cref="AppSettings"/> as JSON, the format of settings.json.</summary>
/// <remarks>
/// <para>
/// The layout is written field by field, so it stays the same whatever the property names in C#
/// become, and each name carries its unit (<c>pollIntervalSeconds</c>) for people who edit it by hand.
/// </para>
/// <para>
/// Reading never fails. A missing value takes its default without a word: a file from an older
/// version lacks the newer settings. A wrong value also takes its default, and is reported. So a
/// broken shutdown setting comes out as <see cref="ShutdownMode.Off"/>. Unknown fields are ignored,
/// for files from a newer version.
/// </para>
/// </remarks>
public static class SettingsJson
{
    /// <summary>The layout version. Raise it only when a field changes meaning.</summary>
    public const int Version = 1;

    private static readonly JsonWriterOptions WriteOptions = new() { Indented = true, NewLine = "\n" };

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly (ShutdownMode Value, string Name)[] Modes =
        [(ShutdownMode.Off, "off"), (ShutdownMode.DryRun, "dryRun"), (ShutdownMode.On, "on")];

    private static readonly (ShutdownAction Value, string Name)[] Actions =
        [(ShutdownAction.Shutdown, "shutdown"), (ShutdownAction.Hibernate, "hibernate")];

    /// <summary>Returns the settings as JSON text, ending with a line break.</summary>
    /// <exception cref="ArgumentException">The settings are not valid (see <see cref="AppSettings.Validate"/>).</exception>
    public static string Write(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Validate() is [string first, ..])
        {
            throw new ArgumentException($"Settings not valid: {first}", nameof(settings));
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, WriteOptions))
        {
            json.WriteStartObject();
            json.WriteNumber("version", Version);
            json.WriteNumber("pollIntervalSeconds", (int)settings.PollInterval.TotalSeconds);
            WriteNumberOrNull(json, "upsRatingVa", settings.RatingVa);
            WriteNumberOrNull(json, "upsRatingW", settings.RatingW);
            json.WriteBoolean("notifications", settings.Notifications);
            json.WriteNumber("historyDays", (int)settings.Retention.Samples.TotalDays);
            json.WriteNumber("minuteHistoryDays", (int)settings.Retention.Minutes.TotalDays);

            ShutdownSettings shutdown = settings.Shutdown;
            json.WriteStartObject("shutdown");
            json.WriteString("mode", Modes.First(mode => mode.Value == shutdown.Mode).Name);
            json.WriteString("action", Actions.First(action => action.Value == shutdown.Action).Name);
            json.WriteNumber("onBatteryMinutes", (int)shutdown.OnBatteryFor.TotalMinutes);
            json.WriteNumber("lowBatteryReadings", shutdown.LowBatteryReadings);
            json.WriteNumber("countdownSeconds", (int)shutdown.Countdown.TotalSeconds);
            json.WriteEndObject();

            WriteBooleanOrNull(json, "checkForUpdates", settings.CheckForUpdates);
            json.WriteString("skippedVersion", settings.SkippedVersion); // null when none

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>Reads settings from JSON text. Never throws: see the remarks of <see cref="SettingsJson"/>.</summary>
    public static SettingsReadResult Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, ReadOptions);
        }
        catch (JsonException ex)
        {
            return new SettingsReadResult(AppSettings.Default, [$"not valid JSON ({ex.Message}); using the defaults"]);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new SettingsReadResult(AppSettings.Default, ["expected an object; using the defaults"]);
            }

            Reader reader = new();
            JsonElement root = document.RootElement;
            AppSettings defaults = AppSettings.Default;
            ShutdownSettings shutdownDefaults = defaults.Shutdown;
            JsonElement? shutdown = reader.Object(root, "shutdown");

            int? ratingVa = reader.OptionalNumber(root, "upsRatingVa", SettingLimits.RatingVa);
            int? ratingW = reader.OptionalNumber(root, "upsRatingW", SettingLimits.RatingW);
            if (ratingVa is { } va && ratingW is { } w && w > va)
            {
                reader.Problems.Add("upsRatingW: cannot be more than upsRatingVa; leaving both empty");
                (ratingVa, ratingW) = (null, null);
            }

            AppSettings settings = new()
            {
                PollInterval = TimeSpan.FromSeconds(
                    reader.Number(root, "pollIntervalSeconds", SettingLimits.PollIntervalSeconds, (int)defaults.PollInterval.TotalSeconds)),
                RatingVa = ratingVa,
                RatingW = ratingW,
                Notifications = reader.Boolean(root, "notifications", defaults.Notifications),
                Retention = new HistoryRetention(
                    TimeSpan.FromDays(reader.Number(root, "historyDays", SettingLimits.HistoryDays, (int)defaults.Retention.Samples.TotalDays)),
                    TimeSpan.FromDays(reader.Number(root, "minuteHistoryDays", SettingLimits.MinuteHistoryDays, (int)defaults.Retention.Minutes.TotalDays))),
                Shutdown = shutdown is not { } rule ? shutdownDefaults : new ShutdownSettings
                {
                    Mode = reader.Choice(rule, "shutdown.mode", "mode", Modes, shutdownDefaults.Mode),
                    Action = reader.Choice(rule, "shutdown.action", "action", Actions, shutdownDefaults.Action),
                    OnBatteryFor = TimeSpan.FromMinutes(reader.Number(
                        rule, "onBatteryMinutes", SettingLimits.OnBatteryMinutes, (int)shutdownDefaults.OnBatteryFor.TotalMinutes, "shutdown.")),
                    LowBatteryReadings = reader.Number(
                        rule, "lowBatteryReadings", SettingLimits.LowBatteryReadings, shutdownDefaults.LowBatteryReadings, "shutdown."),
                    Countdown = TimeSpan.FromSeconds(reader.Number(
                        rule, "countdownSeconds", SettingLimits.CountdownSeconds, (int)shutdownDefaults.Countdown.TotalSeconds, "shutdown.")),
                },
                CheckForUpdates = reader.OptionalBoolean(root, "checkForUpdates"),
                SkippedVersion = reader.OptionalText(root, "skippedVersion"),
            };

            return new SettingsReadResult(settings, reader.Problems);
        }
    }

    private static void WriteNumberOrNull(Utf8JsonWriter json, string name, int? value)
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

    private static void WriteBooleanOrNull(Utf8JsonWriter json, string name, bool? value)
    {
        if (value is { } known)
        {
            json.WriteBoolean(name, known);
        }
        else
        {
            json.WriteNull(name);
        }
    }

    // Reads values, falling back to the default and noting a problem for each wrong one.
    private sealed class Reader
    {
        public List<string> Problems { get; } = [];

        public JsonElement? Object(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Object)
            {
                return value;
            }

            Problems.Add($"{name}: expected an object (got {value.GetRawText()}); using the defaults");
            return null;
        }

        public int Number(JsonElement parent, string name, SettingRange range, int fallback, string prefix = "") =>
            Present(parent, name, out JsonElement value) && value.ValueKind != JsonValueKind.Null
                ? WholeNumber(value, range) ?? Fallback(prefix + name, value, range, fallback)
                : fallback;

        // Null (or missing) means "not entered", not a problem.
        public int? OptionalNumber(JsonElement parent, string name, SettingRange range)
        {
            if (!Present(parent, name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (WholeNumber(value, range) is { } number)
            {
                return number;
            }

            Problems.Add($"{name}: expected a whole number from {range.Min} to {range.Max} or null (got {value.GetRawText()}); leaving it empty");
            return null;
        }

        public bool Boolean(JsonElement parent, string name, bool fallback)
        {
            if (!Present(parent, name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return fallback;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }

            Problems.Add($"{name}: expected true or false (got {value.GetRawText()}); using {(fallback ? "true" : "false")}");
            return fallback;
        }

        // Null (or missing) means "not asked yet", not a problem.
        public bool? OptionalBoolean(JsonElement parent, string name)
        {
            if (!Present(parent, name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }

            Problems.Add($"{name}: expected true, false or null (got {value.GetRawText()}); leaving it empty");
            return null;
        }

        public string? OptionalText(JsonElement parent, string name)
        {
            if (!Present(parent, name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }

            Problems.Add($"{name}: expected text or null (got {value.GetRawText()}); leaving it empty");
            return null;
        }

        public T Choice<T>(JsonElement parent, string path, string name, (T Value, string Name)[] choices, T fallback)
            where T : struct, Enum
        {
            if (!Present(parent, name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return fallback;
            }

            // Matched by name only: a number here must not pick a value.
            string? text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            foreach ((T choice, string choiceName) in choices)
            {
                if (string.Equals(text, choiceName, StringComparison.OrdinalIgnoreCase))
                {
                    return choice;
                }
            }

            string names = string.Join(", ", choices.Select(choice => $"\"{choice.Name}\""));
            string usedName = choices.First(choice => EqualityComparer<T>.Default.Equals(choice.Value, fallback)).Name;
            Problems.Add($"{path}: expected one of {names} (got {value.GetRawText()}); using \"{usedName}\"");
            return fallback;
        }

        private static bool Present(JsonElement parent, string name, out JsonElement value) => parent.TryGetProperty(name, out value);

        private static int? WholeNumber(JsonElement value, SettingRange range) =>
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && range.Contains(number) ? number : null;

        private int Fallback(string path, JsonElement value, SettingRange range, int fallback)
        {
            Problems.Add($"{path}: expected a whole number from {range.Min} to {range.Max} (got {value.GetRawText()}); using {fallback}");
            return fallback;
        }
    }
}
