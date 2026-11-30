// SPDX-License-Identifier: GPL-3.0-or-later

using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Runtime.Versioning;
using UPSight.Cli.Watch;
using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;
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

        Option<double> interval = new("--interval", "-i")
        {
            Description = "Seconds between readings, 0.5 to 3600, with a dot for decimals.",
            DefaultValueFactory = _ => 2.0,
            CustomParser = ParseSeconds,
        };

        Option<bool> mock = new("--mock")
        {
            Description = "Play a simulated power cut instead of reading a real UPS.",
        };

        Option<bool> noColor = new("--no-color")
        {
            Description = "Plain text. Colour is also off when the output is redirected or NO_COLOR is set.",
        };

        Command watch = new("watch", "Show one line per reading until Ctrl+C, with state changes noted.")
        {
            interval,
            mock,
            noColor,
        };
        watch.SetAction((result, cancellationToken) => WatchAsync(
            TimeSpan.FromSeconds(result.GetValue(interval)),
            result.GetValue(mock),
            result.GetValue(noColor),
            cancellationToken));

        return new RootCommand("UPSight: monitor for budget USB UPS units with the generic 0001:0000 chip.")
        {
            list,
            probe,
            watch,
        };
    }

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

    public static async Task<int> WatchAsync(TimeSpan interval, bool mock, bool noColor, CancellationToken cancellationToken)
    {
        IUpsTransport ups;
        if (mock)
        {
            ups = PowerCutScenario.Create();
        }
        else
        {
            IReadOnlyList<UpsDeviceInfo> devices = WindowsHidDiscovery.FindUpsDevices();
            if (devices.Count == 0)
            {
                Console.WriteLine("No UPS found (looking for USB 0001:0000). Try --mock to see a simulated one.");
                return ExitCodes.Failed;
            }

            if (devices.Count > 1)
            {
                Console.WriteLine($"({devices.Count} units found; using the first.)");
            }

            try
            {
                ups = WindowsHidTransport.Open(devices[0]);
            }
            catch (UpsTransportException ex)
            {
                Console.Error.WriteLine($"Communication error: {ex.Message}");
                return ExitCodes.Failed;
            }
        }

        await using (ups)
        {
            try
            {
                var writer = new ConsoleLineWriter(ConsoleLineWriter.ShouldUseColor(noColor));
                string seconds = interval.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);

                // Printed first: reading the details can take a few seconds if the UPS does not answer.
                Console.WriteLine($"UPS: {ups.Device.Product ?? "(no product string)"}  {ups.Device.Path}");
                string details = await DescribeAsync(ups, cancellationToken);
                Console.WriteLine($"{details}reading every {seconds} s, Ctrl+C to stop");
                Console.WriteLine();
                writer.WriteDim(StatusLine.Header);

                await WatchLoop.RunAsync(ups, interval, writer.Write, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Ctrl+C while the details were being read: a normal stop. (The loop handles its own.)
            }
        }

        return ExitCodes.Ok;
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
        Console.WriteLine($"        battery {Show(s.BatteryVoltage, "V")}, temperature {Show(s.Temperature, "°C")}");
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
