// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace UPSight.Transport.WindowsHid;

/// <summary>Small helpers around the raw HID calls, shared by discovery and the transport.</summary>
internal static class HidDevice
{
    /// <summary>
    /// Opens a HID device with zero access rights. That is enough for attribute and string
    /// queries, needs no exclusive access, and cannot send reports to the device.
    /// </summary>
    /// <returns>A handle; check <see cref="SafeHandle.IsInvalid"/>.</returns>
    public static SafeFileHandle OpenZeroAccess(string path) =>
        NativeMethods.CreateFile(path, desiredAccess: 0,
            NativeMethods.FileShareRead | NativeMethods.FileShareWrite,
            securityAttributes: 0, NativeMethods.OpenExisting, flagsAndAttributes: 0, templateFile: 0);

    public static bool TryGetAttributes(SafeFileHandle handle, out NativeMethods.HiddAttributes attributes)
    {
        attributes = new NativeMethods.HiddAttributes
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.HiddAttributes>(),
        };
        return NativeMethods.HidD_GetAttributes(handle, ref attributes);
    }

    /// <summary>The standard USB product string (safe to read on the generic chip).</summary>
    public static string? ReadProductString(SafeFileHandle handle)
    {
        Span<char> buffer = stackalloc char[NativeMethods.MaxStringChars];
        return NativeMethods.HidD_GetProductString(handle, buffer, (uint)(buffer.Length * sizeof(char)))
            ? FromNullTerminated(buffer)
            : null;
    }

    /// <summary>The text up to the first null character.</summary>
    public static string FromNullTerminated(ReadOnlySpan<char> buffer)
    {
        int end = buffer.IndexOf('\0');
        return new string(end >= 0 ? buffer[..end] : buffer);
    }
}
