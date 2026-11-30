// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Cli.Dump;

/// <summary>The reading sequence behind <c>upsight dump</c>.</summary>
internal static class DumpRunner
{
    /// <summary>
    /// Reads the info and rating once, then the status <paramref name="count"/> times,
    /// <paramref name="interval"/> apart. Pass a <c>RecordingTransport</c> to keep the replies.
    /// </summary>
    /// <returns>True if every reading was taken; false if it was cancelled (Ctrl+C) before the end.</returns>
    /// <remarks>Communication errors do not stop it: they are part of what a dump is for.</remarks>
    public static async Task<bool> RunAsync(IUpsTransport ups, int count, TimeSpan interval, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ups);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        try
        {
            await QueryAsync(ups, UpsQuery.Info, cancellationToken).ConfigureAwait(false);
            await QueryAsync(ups, UpsQuery.Rating, cancellationToken).ConfigureAwait(false);

            using PeriodicTimer timer = new(interval);
            for (int reading = 0; reading < count; reading++)
            {
                if (reading > 0)
                {
                    await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
                }

                await QueryAsync(ups, UpsQuery.Status, cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static async Task QueryAsync(IUpsTransport ups, UpsQuery query, CancellationToken cancellationToken)
    {
        try
        {
            await ups.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        }
        catch (UpsTransportException)
        {
            // Recorded by the transport; carry on with the next reading.
        }
    }
}
