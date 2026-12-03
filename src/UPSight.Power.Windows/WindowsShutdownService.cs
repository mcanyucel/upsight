// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Runtime.InteropServices;
using UPSight.Core.Abstractions;
using UPSight.Core.Settings;
using static UPSight.Power.Windows.NativeMethods;

namespace UPSight.Power.Windows;

/// <summary>
/// Shuts Windows down (<c>InitiateShutdownW</c>, apps closed without asking, power off) or
/// hibernates it (<c>SetSuspendState</c>). Both need the shutdown privilege, which every
/// interactive user has but must switch on first.
/// </summary>
/// <remarks>
/// Making one does nothing; only <see cref="TurnOffAsync"/> acts. Never call it from a test: it
/// turns off the machine the test runs on.
/// </remarks>
public sealed class WindowsShutdownService : IShutdownService
{
    public bool IsSimulated => false;

    public bool CanHibernate => IsPwrHibernateAllowed();

    public Task<ShutdownAction> TurnOffAsync(ShutdownAction action) =>
        // SetSuspendState returns only after the computer wakes up again: keep it off the UI thread.
        Task.Run(() => TurnOff(action));

    private static ShutdownAction TurnOff(ShutdownAction action)
    {
        EnableShutdownPrivilege();

        // A battery about to die leaves no time to ask why hibernating failed: shut down instead.
        if (action == ShutdownAction.Hibernate && IsPwrHibernateAllowed()
            && SetSuspendState(hibernate: true, force: false, wakeupEventsDisabled: false))
        {
            return ShutdownAction.Hibernate;
        }

        uint error = InitiateShutdown(
            null, null, gracePeriod: 0, ShutdownForceOthers | ShutdownForceSelf | ShutdownPowerOff, ReasonPowerEnvironment);
        return error == 0
            ? ShutdownAction.Shutdown
            : throw new InvalidOperationException($"Windows refused to shut down: {new Win32Exception((int)error).Message}");
    }

    private static void EnableShutdownPrivilege()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out nint token))
        {
            throw Failed("open the process token");
        }

        try
        {
            if (!LookupPrivilegeValue(null, SeShutdownName, out Luid luid))
            {
                throw Failed("look up the shutdown privilege");
            }

            TokenPrivileges privileges = new() { PrivilegeCount = 1, Luid = luid, Attributes = SePrivilegeEnabled };
            bool adjusted = AdjustTokenPrivileges(
                token, disableAll: false, ref privileges, (uint)Marshal.SizeOf<TokenPrivileges>(), 0, 0);

            // It "succeeds" without the privilege too, and says so only through the last error.
            if (!adjusted || Marshal.GetLastPInvokeError() == ErrorNotAllAssigned)
            {
                throw Failed("switch on the shutdown privilege");
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    private static InvalidOperationException Failed(string what) =>
        new($"Could not {what}: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
}
