// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Monitoring;

namespace UPSight.Core.Rules;

/// <summary>A notification for the user, such as a Windows toast.</summary>
public sealed record UpsNotification(string Title, string Body);

/// <summary>Decides which state changes are worth a notification, and what it says.</summary>
public static class NotificationRules
{
    /// <summary>The notification for a state change, or null if it is not worth one.</summary>
    public static UpsNotification? For(UpsStateChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        (UpsState from, UpsState to) = change;

        return to switch
        {
            // A low battery flag that flickers off again is not a new power cut.
            UpsState.OnBattery when from != UpsState.LowBattery =>
                new("Power cut", "The UPS is running on battery."),
            UpsState.LowBattery =>
                new("Battery low", "The UPS may turn off soon. Save your work."),
            UpsState.Fault =>
                new("UPS fault", "The UPS reports a fault, or that it is shutting down."),
            UpsState.CommLost =>
                new("UPS not answering", "UPSight cannot read the UPS, so a power cut would go unnoticed."),
            UpsState.OnMains => from switch
            {
                UpsState.OnBattery or UpsState.LowBattery =>
                    new("Power restored", "The UPS is back on mains and charging the battery."),
                UpsState.Fault => new("UPS fault cleared", "The UPS is on mains."),
                UpsState.CommLost => new("UPS answering again", "The UPS is on mains."),
                _ => null, // from Unknown: the app has just started, all is well
            },
            _ => null,
        };
    }
}
