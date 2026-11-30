// SPDX-License-Identifier: GPL-3.0-or-later

using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using UPSight.Cli.Dump;
using UPSight.Cli.Watch;
using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;
using UPSight.Transport.Mock;
using UPSight.Transport.WindowsHid;

namespace UPSight.Cli;

[SupportedOSPlatform("windows")]
internal static class Commands
{
    /// <summary>Builds the command tree: every subcommand, its options and its action.</summary>
    public static RootCommand CreateRoot()
    {
        Command list = new("list", "List connected UPS units (USB 0001:0000). Sends no UPS command.");
        list.SetAction(_ => List());

        Command probe = new("probe", "Read status, info and rating once from the first UPS found.");
        probe.SetAction((_, cancellationToken) => ProbeAsync(cancellationToken));

        Option<double> watchInterval = IntervalOption(defaultSeconds: 2);
        watchInterval.Description += " A replay uses the recorded pace unless this is given.";

        Option<bool> watchMock = new("--mock")
        {
            Description = "Play a simulated power cut instead of reading a real UPS.",
        };

        Option<string> replay = new("--replay")
        {
            Description = "Play back a file made by 'upsight dump' instead of reading a real UPS.",
            HelpName = "dump.json",
        };

        Option<bool> noColor = new("--no-color")
        {
            Description = "Plain text. Colour is also off when the output is redirected or NO_COLOR is set.",
        };

        Command watch = new("watch", "Show one line per reading until Ctrl+C, with state changes noted.")
        {
            watchInterval,
            watchMock,
            replay,
            noColor,
        };
        watch.Validators.Add(result =>
        {
            if (result.GetResult(watchMock) is { Implicit: false } && result.GetResult(replay) is { Implicit: false })
            {
                result.AddError("Use either --mock or --replay, not both.");
            }
        });
        watch.SetAction((result, cancellationToken) => WatchAsync(
            result.GetResult(watchInterval) is { Implicit: false } ? TimeSpan.FromSeconds(result.GetValue(watchInterval)) : null,
            result.GetValue(watchMock),
            result.GetValue(replay),
            result.GetValue(noColor),
            cancellationToken));

        Option<int> count = new("--count", "-n")
        {
            Description = "How many status readings to take, 1 to 1000.",
            DefaultValueFactory = _ => 10,
            CustomParser = ParseCount,
        };

        Option<double> dumpInterval = IntervalOption(defaultSeconds: 1);

        Option<bool> dumpMock = new("--mock")
        {
            Description = "Dump the simulated UPS from 'watch --mock' instead of a real one.",
        };

        Command dump = new(
            "dump",
            "Read the UPS several times and print the raw replies as JSON for a bug report: upsight dump > dump.json")
        {
            count,
            dumpInterval,
            dumpMock,
        };
        dump.SetAction((result, cancellationToken) => DumpAsync(
            result.GetValue(count),
            TimeSpan.FromSeconds(result.GetValue(dumpInterval)),
            result.GetValue(dumpMock),
            cancellationToken));

        return new RootCommand("UPSight: monitor for budget USB UPS units with the generic 0001:0000 chip.")
        {
            list,
            probe,
            watch,
            dump,
        };
    }

    private static Option<double> IntervalOption(double defaultSeconds) => new("--interval", "-i")
    {
        Description = "Seconds between readings, 0.5 to 3600, with a dot for decimals.",
        DefaultValueFactory = _ => defaultSeconds,
        CustomParser = ParseSeconds,
    };

    // Parsed by hand for two reasons: the built-in parser follows the system language, so on a
    // Turkish Windows "0.5" would mean 5; and a validator cannot reject "abc" (it throws instead).
    private static double ParseSeconds(ArgumentResult result)
    {
        string text = result.Tokens.Count == 1 ? result.Tokens[0].Value : string.Empty;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
            && seconds is >= 0.5 and <= 3600)
        {
            return seconds;
        }

        result.AddError($"--interval must be a number of seconds from 0.5 to 3600, such as 2 or 0.5 (got '{text}').");
        return 0;
    }

    private static int ParseCount(ArgumentResult result)
    {
        string text = result.Tokens.Count == 1 ? result.Tokens[0].Value : string.Empty;
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count)
            && count is >= 1 and <= 1000)
        {
            return count;
        }

        result.AddError($"--count must be a whole number from 1 to 1000 (got '{text}').");
        return 0;
    }

    public static int List()
    {
        IReadOnlyList<UpsDeviceInfo> devices = WindowsHidDiscovery.FindUpsDevices();
        if (devices.Count == 0)
        {
            Console.WriteLine("No UPS found (looking for USB 0001:0000).");
            return ExitCodes.Failed;
        }

        foreach ((int number, UpsDeviceInfo device) in devices.Index())
        {
            Console.WriteLine($"[{number}] {device.VendorId:X4}:{device.ProductId:X4}  {device.Product ?? "(no product string)"}");
            Console.WriteLine($"    {device.Path}");
        }

        return ExitCodes.Ok;
    }

    public static async Task<int> ProbeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<UpsDeviceInfo> devices = WindowsHidDiscovery.FindUpsDevices();
        if (devices.Count == 0)
        {
            Console.WriteLine("No UPS found (looking for USB 0001:0000).");
            return ExitCodes.Failed;
        }

        UpsDeviceInfo device = devices[0];
        Console.WriteLine($"UPS: {device.Product ?? "(no product string)"}  {device.Path}");
        if (devices.Count > 1)
        {
            Console.WriteLine($"({devices.Count} units found; using the first.)");
        }

        try
        {
            await using WindowsHidTransport ups = WindowsHidTransport.Open(device);

            PrintStatus(await ups.QueryAsync(UpsQuery.Status, cancellationToken));
            PrintInfo(await ups.QueryAsync(UpsQuery.Info, cancellationToken));
            PrintRating(await ups.QueryAsync(UpsQuery.Rating, cancellationToken));
            return ExitCodes.Ok;
        }
        catch (UpsTransportException ex)
        {
            Console.Error.WriteLine($"Communication error: {ex.Message}");
            return ExitCodes.Failed;
        }
    }

    /// <param name="interval">The time between readings, or null for the default (2 s, or the recorded pace).</param>
    /// <param name="mock">Play the simulated power cut.</param>
    /// <param name="replayPath">A dump file to play back, or null.</param>
    /// <param name="noColor">Turn colour off.</param>
    /// <param name="cancellationToken">Cancelled by Ctrl+C.</param>
    public static async Task<int> WatchAsync(
        TimeSpan? interval,
        bool mock,
        string? replayPath,
        bool noColor,
        CancellationToken cancellationToken)
    {
        IUpsTransport? ups;
        int? count = null; // a replay stops after its last status reading
        if (replayPath is not null)
        {
            Recording? recording = LoadRecording(replayPath);
            count = recording?.Readings.Count(reading => reading.Query == UpsQuery.Status);
            if (recording is null || count == 0)
            {
                if (count == 0)
                {
                    Console.Error.WriteLine($"{replayPath} has no status readings to play back.");
                }

                return ExitCodes.Failed;
            }

            // A hand-edited file could ask for any pace; keep it within what --interval allows.
            interval ??= recording.Interval is { } recorded
                ? TimeSpan.FromMilliseconds(Math.Clamp(recorded.TotalMilliseconds, 500, 3_600_000))
                : null;
            ups = MockTransport.FromRecording(recording);
            Console.WriteLine(
                $"Replaying {replayPath}: {count} status readings taken {recording.Taken.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}"
                + (recording.Upsight is { } version ? $" by UPSight {version}" : string.Empty)
                + ".");
            Console.WriteLine("(The time column shows the time now, not when the readings were taken.)");
        }
        else
        {
            ups = mock ? PowerCutScenario.Create() : OpenFirst(Console.Out).Ups;
            if (ups is null)
            {
                return ExitCodes.Failed;
            }
        }

        TimeSpan every = interval ?? TimeSpan.FromSeconds(2);

        await using (ups)
        {
            try
            {
                var writer = new ConsoleLineWriter(ConsoleLineWriter.ShouldUseColor(noColor));
                string seconds = every.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);

                // Printed first: reading the details can take a few seconds if the UPS does not answer.
                Console.WriteLine($"UPS: {ups.Device.Product ?? "(no product string)"}  {ups.Device.Path}");
                string details = await DescribeAsync(ups, cancellationToken);
                Console.WriteLine($"{details}reading every {seconds} s, Ctrl+C to stop");
                Console.WriteLine();
                writer.WriteDim(StatusLine.Header);

                await WatchLoop.RunAsync(ups, every, writer.Write, count, cancellationToken);
                if (count is { } readings && !cancellationToken.IsCancellationRequested)
                {
                    Console.WriteLine();
                    Console.WriteLine($"End of recording ({readings} status readings).");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Ctrl+C while the details were being read: a normal stop. (The loop handles its own.)
            }
        }

        return ExitCodes.Ok;
    }

    public static async Task<int> DumpAsync(int count, TimeSpan interval, bool mock, CancellationToken cancellationToken)
    {
        // Standard output is the JSON file, so every message goes to standard error.
        (IUpsTransport? ups, int? devicesFound) = mock ? (PowerCutScenario.Create(), null) : OpenFirst(Console.Error);
        if (ups is null)
        {
            return ExitCodes.Failed;
        }

        DateTimeOffset taken = DateTimeOffset.Now;
        await using RecordingTransport recorder = new(ups);

        string seconds = interval.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        Console.Error.WriteLine($"UPS: {ups.Device.Product ?? "(no product string)"}  {ups.Device.Path}");
        Console.Error.WriteLine($"Reading info, rating and {count} status replies, {seconds} s apart. Ctrl+C stops early.");

        bool complete = await DumpRunner.RunAsync(recorder, count, interval, cancellationToken);

        Recording recording = new()
        {
            Device = ups.Device,
            Readings = recorder.Readings,
            Taken = taken,
            Upsight = typeof(Commands).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            Os = RuntimeInformation.OSDescription,
            Runtime = RuntimeInformation.FrameworkDescription,
            DevicesFound = devicesFound,
            Interval = interval,
        };
        Console.Out.Write(RecordingJson.Write(recording));

        int errors = recording.Readings.Count(reading => reading.Error is not null);
        Console.Error.WriteLine(
            $"{(complete ? "Done" : "Stopped early")}: {recording.Readings.Count} replies, {errors} with errors.");
        return ExitCodes.Ok;
    }

    // Reads a dump file. Returns null, after saying why, if it cannot be read.
    private static Recording? LoadRecording(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Cannot read {path}: {ex.Message}");
            return null;
        }

        try
        {
            return RecordingJson.Read(text);
        }
        catch (FormatException ex)
        {
            Console.Error.WriteLine($"{path} is not a dump this UPSight can read. {ex.Message}");
            return null;
        }
    }

    // Finds the UPS units and opens the first. Returns no transport, after saying why, if that
    // fails. Found is how many units were connected.
    private static (IUpsTransport? Ups, int? Found) OpenFirst(TextWriter messages)
    {
        IReadOnlyList<UpsDeviceInfo> devices = WindowsHidDiscovery.FindUpsDevices();
        if (devices.Count == 0)
        {
            messages.WriteLine("No UPS found (looking for USB 0001:0000). Try --mock to see a simulated one.");
            return (null, 0);
        }

        if (devices.Count > 1)
        {
            messages.WriteLine($"({devices.Count} units found; using the first.)");
        }

        try
        {
            return (WindowsHidTransport.Open(devices[0]), devices.Count);
        }
        catch (UpsTransportException ex)
        {
            Console.Error.WriteLine($"Communication error: {ex.Message}");
            return (null, devices.Count);
        }
    }

    // Model, firmware and battery voltage for the header, read once. Optional: if the UPS does
    // not answer here, the loop reports it on the first reading.
    private static async Task<string> DescribeAsync(IUpsTransport ups, CancellationToken cancellationToken)
    {
        List<string> parts = [];
        try
        {
            if (InfoParser.TryParse(await ups.QueryAsync(UpsQuery.Info, cancellationToken), out UpsInfo? info))
            {
                parts.AddRange(new[] { info.Manufacturer, info.Model }.OfType<string>());
                if (info.FirmwareVersion is { } firmware)
                {
                    parts.Add($"firmware {firmware}");
                }
            }

            if (RatingParser.TryParse(await ups.QueryAsync(UpsQuery.Rating, cancellationToken), out UpsRating? rating)
                && rating.NominalBatteryVoltage is { } battery)
            {
                parts.Add($"{battery.ToString("0.#", CultureInfo.InvariantCulture)} V battery");
            }
        }
        catch (UpsTransportException)
        {
            // Leave the details out; the first reading shows the error.
        }

        return parts.Count == 0 ? string.Empty : string.Join(", ", parts) + "; ";
    }

    private static void PrintStatus(string raw)
    {
        Console.WriteLine();
        Console.WriteLine($"Status  raw \"{RawText.Visible(raw)}\"");
        if (!StatusParser.TryParse(raw, out UpsStatus? s))
        {
            Console.WriteLine("        not a valid Q1 reply");
            return;
        }

        Console.WriteLine($"        input   {Show(s.InputVoltage, "V")} (last fault {Show(s.InputFaultVoltage, "V")}), {Show(s.InputFrequency, "Hz")}");
        Console.WriteLine($"        output  {Show(s.OutputVoltage, "V")}, load {Show(s.LoadPercent, "%")}");
        Console.WriteLine($"        battery {Show(s.BatteryVoltage, "V")}, temperature {Show(s.Temperature, "C")}");
        Console.WriteLine($"        flags   {s.Flags}");
    }

    private static void PrintInfo(string raw)
    {
        Console.WriteLine();
        Console.WriteLine($"Info    raw \"{RawText.Visible(raw)}\"");
        if (!InfoParser.TryParse(raw, out UpsInfo? i))
        {
            Console.WriteLine("        not a valid I reply");
            return;
        }

        Console.WriteLine($"        manufacturer {i.Manufacturer ?? "(blank)"}, model {i.Model ?? "(blank)"}, firmware {i.FirmwareVersion ?? "(blank)"}");
    }

    private static void PrintRating(string raw)
    {
        Console.WriteLine();
        Console.WriteLine($"Rating  raw \"{RawText.Visible(raw)}\"");
        if (!RatingParser.TryParse(raw, out UpsRating? r))
        {
            Console.WriteLine("        not a valid F reply");
            return;
        }

        Console.WriteLine($"        {Show(r.RatedVoltage, "V")}, {Show(r.RatedCurrent, "A")}, battery {Show(r.NominalBatteryVoltage, "V")}, {Show(r.RatedFrequency, "Hz")}");
    }

    private static string Show(double? value, string unit) => value is { } v ? $"{v:0.0#} {unit}" : "n/a";

    private static string Show(int? value, string unit) => value is { } v ? $"{v} {unit}" : "n/a";
}
