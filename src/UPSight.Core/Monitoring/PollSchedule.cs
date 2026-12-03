// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Monitoring;

/// <summary>
/// When to read the UPS next: at the user's interval while all is well on mains, and every
/// <see cref="Fast"/> otherwise, so a slow rate never delays following a power cut (decided
/// 2026-12-03, see docs/ARCHITECTURE.md).
/// </summary>
public static class PollSchedule
{
    /// <summary>
    /// The interval off mains and after a failed reading. The chip refreshes its reply only every 3 to
    /// 4 s, so faster gains nothing (docs/PROTOCOL.md).
    /// </summary>
    public static readonly TimeSpan Fast = TimeSpan.FromSeconds(2);

    /// <summary>The time from the start of <paramref name="last"/> to the next reading.</summary>
    /// <param name="last">The latest reading.</param>
    /// <param name="mainsInterval">The user's interval on mains.</param>
    public static TimeSpan After(UpsSample last, TimeSpan mainsInterval)
    {
        ArgumentNullException.ThrowIfNull(last);
        bool allWell = last.State == UpsState.OnMains && last.Error is null;
        return allWell ? mainsInterval : TimeSpan.FromTicks(Math.Min(Fast.Ticks, mainsInterval.Ticks));
    }
}
