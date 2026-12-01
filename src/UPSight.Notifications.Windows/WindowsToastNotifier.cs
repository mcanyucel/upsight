// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Security;
using Microsoft.Win32;
using UPSight.Core.Abstractions;
using UPSight.Core.Rules;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace UPSight.Notifications.Windows;

/// <summary>Shows notifications as Windows toasts, which also land in the notification centre.</summary>
/// <remarks>
/// An app without an installer has no app ID (AUMID) that Windows knows. A key under
/// HKCU\Software\Classes\AppUserModelId gives it one, with the name and icon the toasts show.
/// The installer must remove that key on uninstall (see docs/ROADMAP.md, M5).
/// </remarks>
public sealed class WindowsToastNotifier : INotifier
{
    /// <summary>The app ID the toasts are shown under.</summary>
    public const string AppId = "UPSight";

    // Every state toast has the same tag, so a new one replaces the last in the notification centre.
    private const string Tag = "state";
    private const string Group = "ups";

    private readonly ToastNotifier? _notifier;

    /// <param name="iconPath">A PNG for the toast header, or null for the default.</param>
    public WindowsToastNotifier(string? iconPath = null)
    {
        try
        {
            Register(iconPath);
            _notifier = ToastNotificationManager.CreateToastNotifier(AppId);
        }
        catch (Exception ex)
        {
            // No toasts (Windows Server without the shell, a locked-down registry, ...): monitoring goes on.
            Trace.WriteLine($"UPSight: toasts are off: {ex.Message}");
        }
    }

    public void Notify(UpsNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (_notifier is null)
        {
            return;
        }

        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(
                "<toast><visual><binding template=\"ToastGeneric\">"
                + $"<text>{SecurityElement.Escape(notification.Title)}</text>"
                + $"<text>{SecurityElement.Escape(notification.Body)}</text>"
                + "</binding></visual></toast>");
            _notifier.Show(new ToastNotification(xml) { Tag = Tag, Group = Group });
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"UPSight: a toast failed: {ex.Message}");
        }
    }

    private static void Register(string? iconPath)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey($"Software\\Classes\\AppUserModelId\\{AppId}");
        key.SetValue("DisplayName", "UPSight");
        if (iconPath is not null)
        {
            key.SetValue("IconUri", iconPath);
        }
    }
}
