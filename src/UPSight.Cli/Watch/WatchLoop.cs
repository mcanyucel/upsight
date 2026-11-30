// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;

namespace UPSight.Cli.Watch;

/// <summary>The polling loop behind <c>upsight watch</c>: read the status, write a line, wait, repeat.</summary>
internal static class WatchLoop
{
    /// <summary>
    /// Reads the status every <paramref name="interval"/> and passes one line per reading to
    /// <paramref name="write"/>, until <paramref name="cancellationToken"/> is cancelled or
    /// <paramref name="count"/> readings have been taken.
    /// </summary>
    /// <param name="count">How many readings to take, or null to go on until cancelled.</param>
    /// <remarks>
    /// Communication errors and unreadable replies become error lines; the loop keeps going.
    /// Cancellation (Ctrl+C) is the normal way to stop, so it returns instead of throwing.
    /// </remarks>
    public static async Task RunAsync(
        IUpsTransport ups,
        TimeSpan interval,
        Action<WatchLine> write,
        int? count,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ups);
        ArgumentNullException.ThrowIfNull(write);

        // Kept across errors, so a power cut during a communication error is still noticed.
        UpsStatusFlags? previous = null;
        bool failed = false;
        int taken = 0;

        // A PeriodicTimer does not drift, and skips ticks that were missed while a query hung.
        using PeriodicTimer timer = new(interval);
        try
        {
            do
            {
                DateTimeOffset now = DateTimeOffset.Now;
                try
                {
                    string raw = await ups.QueryAsync(UpsQuery.Status, cancellationToken).ConfigureAwait(false);
                    if (StatusParser.TryParse(raw, out UpsStatus? status))
                    {
                        write(StatusLine.ForStatus(now, status, previous, recovered: failed));
                        previous = status.Flags;
                        failed = false;
                    }
                    else
                    {
                        write(StatusLine.ForError(now, $"not a valid status reply: \"{RawText.Visible(raw)}\""));
                        failed = true;
                    }
                }
                catch (UpsTransportException ex)
                {
                    write(StatusLine.ForError(now, ex.Message));
                    failed = true;
                }

                if (++taken == count)
                {
                    break;
                }
            }
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C: stop quietly.
        }
    }
}
