// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Rules;

namespace UPSight.Core.Abstractions;

/// <summary>Shows notifications to the user, such as Windows toasts.</summary>
public interface INotifier
{
    /// <summary>Shows one notification. Never throws: a failed notification must not stop monitoring.</summary>
    void Notify(UpsNotification notification);
}
