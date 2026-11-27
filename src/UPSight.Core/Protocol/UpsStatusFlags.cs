// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Protocol;

/// <summary>
/// The 8 status bits at the end of a <c>Q1</c> reply. The reply lists them as
/// text, most significant first: the leftmost character is <see cref="UtilityFail" /> (b7).
/// </summary>
[Flags]
public enum UpsStatusFlags : byte
{
    None = 0,

    /// <summary>b0: the beeper is on.</summary>
    BeeperOn = 1 << 0,

    /// <summary>b1: a UPS shutdown is active.</summary>
    ShutdownActive = 1 << 1,

    /// <summary>b2: a self-test is running.</summary>
    TestInProgress = 1 << 2,

    /// <summary>b3: standby or line-interactive UPS. Not set means an online UPS.</summary>
    StandbyType = 1 << 3,

    /// <summary>b4: the UPS reports an internal failure.</summary>
    UpsFailed = 1 << 4,

    /// <summary>b5: bypass, or boost/buck (AVR) is active.</summary>
    BypassOrAvr = 1 << 5,

    /// <summary>b6: the battery is low.</summary>
    BatteryLow = 1 << 6,

    /// <summary>b7: mains has failed; the UPS is running on battery.</summary>
    UtilityFail = 1 << 7,
}
