// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>
/// What <c>upsight dump</c> writes: the raw replies of one UPS, in order and with timing, plus
/// enough about the computer to make sense of a bug report.
/// </summary>
/// <remarks>
/// Only raw replies are kept, never parsed values: those can always be worked out again, and
/// a parser bug cannot hide what the UPS really sent. Saved as JSON by <see cref="RecordingJson"/>.
/// </remarks>
public sealed record Recording
{
    /// <summary>The value of the <c>format</c> field. Change the number if the layout changes.</summary>
    public const string FormatName = "upsight-dump/1";

    /// <summary>The UPS that was read.</summary>
    public required UpsDeviceInfo Device { get; init; }

    /// <summary>Every query, in the order it was sent.</summary>
    public required IReadOnlyList<RecordedReading> Readings { get; init; }

    /// <summary>When the recording started, in the computer's local time.</summary>
    public required DateTimeOffset Taken { get; init; }

    /// <summary>The UPSight version that made the recording.</summary>
    public string? Upsight { get; init; }

    /// <summary>The operating system, for example <c>Microsoft Windows 10.0.26300</c>.</summary>
    public string? Os { get; init; }

    /// <summary>The .NET runtime, for example <c>.NET 11.0.0</c>.</summary>
    public string? Runtime { get; init; }

    /// <summary>How many matching UPS units were connected, or null if none were looked for.</summary>
    public int? DevicesFound { get; init; }

    /// <summary>The time asked for between status readings.</summary>
    public TimeSpan? Interval { get; init; }
}
