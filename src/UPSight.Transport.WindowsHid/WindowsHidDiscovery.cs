// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Win32.SafeHandles;
using UPSight.Core.Abstractions;

namespace UPSight.Transport.WindowsHid;

/// <summary>Finds UPS units with the generic <c>0001:0000</c> chip among the HID devices.</summary>
public static class WindowsHidDiscovery
{
    public const ushort GenericChipVendorId = 0x0001;
    public const ushort GenericChipProductId = 0x0000;

    /// <summary>Lists the connected UPS units. Never sends a UPS command.</summary>
    /// <remarks>
    /// Every HID device is opened with zero access to read its vendor and product ID, which
    /// Windows answers from its own cache. Only a matching device is asked for its product string.
    /// </remarks>
    /// <exception cref="UpsTransportException">Windows could not list the HID devices.</exception>
    public static IReadOnlyList<UpsDeviceInfo> FindUpsDevices()
    {
        List<UpsDeviceInfo> found = [];
        foreach (string path in ListHidDevicePaths())
        {
            using SafeFileHandle handle = HidDevice.OpenZeroAccess(path);
            if (handle.IsInvalid || !HidDevice.TryGetAttributes(handle, out var attributes))
            {
                continue;   // unplugged meanwhile, or not ours to care about
            }

            if (attributes.VendorId == GenericChipVendorId && attributes.ProductId == GenericChipProductId)
            {
                found.Add(new UpsDeviceInfo(path, attributes.VendorId, attributes.ProductId,
                    HidDevice.ReadProductString(handle)));
            }
        }

        return found;
    }

    // Asks Windows for the device paths of all present HID interfaces: a list of
    // null-terminated strings, ended by an extra null ("multi-sz").
    private static string[] ListHidDevicePaths()
    {
        Guid hidClass = NativeMethods.HidInterfaceClass;
        while (true)
        {
            int result = NativeMethods.CM_Get_Device_Interface_List_Size(
                out uint length, in hidClass, null, NativeMethods.CmGetDeviceInterfaceListPresent);
            if (result != NativeMethods.CrSuccess)
            {
                throw new UpsTransportException($"Windows could not list HID devices (CONFIGRET 0x{result:X2}).");
            }

            char[] buffer = new char[length];
            result = NativeMethods.CM_Get_Device_Interface_List(
                in hidClass, null, buffer, length, NativeMethods.CmGetDeviceInterfaceListPresent);
            if (result == NativeMethods.CrBufferSmall)
            {
                continue;   // a device was plugged in between the two calls; ask again
            }

            if (result != NativeMethods.CrSuccess)
            {
                throw new UpsTransportException($"Windows could not list HID devices (CONFIGRET 0x{result:X2}).");
            }

            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
