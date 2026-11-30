// SPDX-License-Identifier: GPL-3.0-or-later

using System.CommandLine;
using System.Runtime.Versioning;
using System.Text;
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

        return new RootCommand("UPSight: monitor for budget USB UPS units with the generic 0001:0000 chip.")
        {
            list,
            probe,
        };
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

    private static void PrintStatus(string raw)
    {
        Console.WriteLine();
        Console.WriteLine($"Status  raw \"{Visible(raw)}\"");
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
        Console.WriteLine($"Info    raw \"{Visible(raw)}\"");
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
        Console.WriteLine($"Rating  raw \"{Visible(raw)}\"");
        if (!RatingParser.TryParse(raw, out UpsRating? r))
        {
            Console.WriteLine("        not a valid F reply");
            return;
        }

        Console.WriteLine($"        {Show(r.RatedVoltage, "V")}, {Show(r.RatedCurrent, "A")}, battery {Show(r.NominalBatteryVoltage, "V")}, {Show(r.RatedFrequency, "Hz")}");
    }

    private static string Show(double? value, string unit) => value is { } v ? $"{v:0.0#} {unit}" : "n/a";

    private static string Show(int? value, string unit) => value is { } v ? $"{v} {unit}" : "n/a";

    // Shows control characters as escapes, so "\r" or "\0" in a reply are visible instead of
    // moving the cursor. Used for raw replies only.
    private static string Visible(string raw)
    {
        var text = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            text.Append(c switch
            {
                '\r' => @"\r",
                '\n' => @"\n",
                '\t' => @"\t",
                '\0' => @"\0",
                _ when char.IsControl(c) => $@"\x{(int)c:X2}",
                _ => c.ToString(),
            });
        }

        return text.ToString();
    }
}
