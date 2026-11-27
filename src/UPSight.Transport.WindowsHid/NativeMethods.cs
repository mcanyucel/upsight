// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace UPSight.Transport.WindowsHid;

/// <summary>
/// The Windows functions UPSight calls. Declarations only, no logic.
/// </summary>
internal static partial class NativeMethods
{

    /// <summary>GUID_DEVINTERFACE_HID: the device interface class of every HID device.</summary>
    public static readonly Guid HidInterfaceClass = new("4d1e55b2-f16f-11cf-88cb-001111000030");

    public const uint FileShareRead = 0x1;
    public const uint FileShareWrite = 0x2;
    public const uint OpenExisting = 3;

    public const int CrSuccess = 0x00;
    public const int CrBufferSmall = 0x1A;
    public const uint CmGetDeviceInterfaceListPresent = 0x0;

    /// <summary>USB string descriptors hold at most 126 UTF-16 characters, plus a terminating null.</summary>
    public const int MaxStringChars = 127;

    [StructLayout(LayoutKind.Sequential)]
    public struct HiddAttributes
    {
        public uint Size;
        public ushort VendorId;
        public ushort ProductId;
        public ushort VersionNumber;
    }

    // ---- kernel32.dll ----

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    public static partial SafeFileHandle CreateFile(
        string fileName, uint desiredAccess, uint shareMode, nint securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, nint templateFile);


    // ---- hid.dll ----
    // These return BOOLEAN, a 1-byte value, not the 4-byte Win32 BOOL. Hence U1.

    [LibraryImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool HidD_GetAttributes(SafeFileHandle device, ref HiddAttributes attributes);

    [LibraryImport("hid.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool HidD_GetProductString(SafeFileHandle device, Span<char> buffer, uint bufferBytes);

    [LibraryImport("hid.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool HidD_GetIndexedString(
        SafeFileHandle device, uint stringIndex, Span<char> buffer, uint bufferBytes);

    // ---- cfgmgr32.dll ----
    // These return a CONFIGRET code (CrSuccess on success) instead of setting the last error.

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW",
        StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CM_Get_Device_Interface_List_Size(
        out uint length, in Guid interfaceClassGuid, string? deviceId, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW",
        StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CM_Get_Device_Interface_List(
        in Guid interfaceClassGuid, string? deviceId, Span<char> buffer, uint bufferLength, uint flags);

}
