// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security;
using Microsoft.Win32;

namespace UPSight.App.Startup;

/// <summary>
/// Start with Windows through the user's <c>Run</c> key: a value named UPSight holding the app's
/// path and <c>--hidden</c>, so the app starts in the tray. Per user, so no administrator rights.
/// </summary>
public sealed class RunKeyStartup : IStartupRegistration
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "UPSight";

    private readonly string _keyPath;

    /// <param name="executable">The app's full path.</param>
    /// <param name="keyPath">The key under HKEY_CURRENT_USER; another one only in tests.</param>
    public RunKeyStartup(string executable, string keyPath = RunKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(executable);
        ArgumentException.ThrowIfNullOrEmpty(keyPath);
        Command = $"\"{executable}\" {AppArgs.HiddenFlag}";
        _keyPath = keyPath;
    }

    /// <summary>What Windows runs, such as <c>"C:\Apps\UPSight\UPSight.App.exe" --hidden</c>.</summary>
    public string Command { get; }

    public bool IsAvailable => true;

    public bool IsEnabled
    {
        get
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_keyPath);
                return key?.GetValue(ValueName) is string value && string.Equals(value, Command, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                return false;
            }
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true);
            key.SetValue(ValueName, Command, RegistryValueKind.String);
        }
        else
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
