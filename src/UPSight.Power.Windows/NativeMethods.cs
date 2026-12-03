// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;

namespace UPSight.Power.Windows;

/// <summary>The Windows functions that turn the computer off. Declarations only, no logic.</summary>
internal static partial class NativeMethods
{
    public const uint TokenAdjustPrivileges = 0x0020;
    public const uint TokenQuery = 0x0008;
    public const uint SePrivilegeEnabled = 0x00000002;
    public const string SeShutdownName = "SeShutdownPrivilege";
    public const int ErrorNotAllAssigned = 1300;

    /// <summary>Log off the other sessions too, without asking.</summary>
    public const uint ShutdownForceOthers = 0x00000001;

    /// <summary>Close the apps of this session without asking ("Save changes?" would block).</summary>
    public const uint ShutdownForceSelf = 0x00000002;

    /// <summary>Turn the power off after shutting down.</summary>
    public const uint ShutdownPowerOff = 0x00000008;

    /// <summary>
    /// SHTDN_REASON_MAJOR_POWER | SHTDN_REASON_MINOR_ENVIRONMENT, unplanned: what the event log
    /// records as the reason.
    /// </summary>
    public const uint ReasonPowerEnvironment = 0x00060000 | 0x0000000C;

    [StructLayout(LayoutKind.Sequential)]
    public struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    // TOKEN_PRIVILEGES with room for one privilege, which is all UPSight asks for.
    [StructLayout(LayoutKind.Sequential)]
    public struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    // ---- kernel32.dll ----

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    // ---- advapi32.dll ----

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenProcessToken(nint process, uint desiredAccess, out nint token);

    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool LookupPrivilegeValue(string? systemName, string name, out Luid luid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AdjustTokenPrivileges(
        nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivileges newState,
        uint bufferLength, nint previousState, nint returnLength);

    /// <summary>Returns a Win32 error code; 0 is success.</summary>
    [LibraryImport("advapi32.dll", EntryPoint = "InitiateShutdownW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint InitiateShutdown(string? machineName, string? message, uint gracePeriod, uint flags, uint reason);

    // ---- powrprof.dll ----
    // These return BOOLEAN, a 1-byte value, not the 4-byte Win32 BOOL. Hence U1.

    [LibraryImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool IsPwrHibernateAllowed();

    /// <summary>Returns once the computer has woken up again, or at once on failure.</summary>
    [LibraryImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SetSuspendState(
        [MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool force,
        [MarshalAs(UnmanagedType.U1)] bool wakeupEventsDisabled);
}
