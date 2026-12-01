// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Transport.WindowsHid;

/// <summary>Opens the first connected UPS with the generic <c>0001:0000</c> chip.</summary>
public sealed class WindowsHidUpsSource : IUpsSource
{
    /// <summary>The problem reported when no matching device is connected.</summary>
    public const string NoUpsFound = "No UPS found (looking for USB 0001:0000).";

    public bool IsSimulated => false;

    /// <summary>Lists the devices and opens the first. Sends no UPS command.</summary>
    public UpsOpenResult OpenFirst()
    {
        IReadOnlyList<UpsDeviceInfo> devices;
        try
        {
            devices = WindowsHidDiscovery.FindUpsDevices();
        }
        catch (UpsTransportException ex)
        {
            return new UpsOpenResult(null, null, $"Cannot list the USB devices: {ex.Message}");
        }

        if (devices.Count == 0)
        {
            return new UpsOpenResult(null, 0, NoUpsFound);
        }

        try
        {
            return new UpsOpenResult(WindowsHidTransport.Open(devices[0]), devices.Count, null);
        }
        catch (UpsTransportException ex)
        {
            return new UpsOpenResult(null, devices.Count, $"Communication error: {ex.Message}");
        }
    }
}
