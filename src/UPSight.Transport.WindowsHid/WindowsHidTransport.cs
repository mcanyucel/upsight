// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;

namespace UPSight.Transport.WindowsHid;

/// <summary>
/// Talks to a generic <c>0001:0000</c> UPS by reading USB string descriptors through the
/// in-box Windows HID driver. No driver installation needed.
/// </summary>
public sealed class WindowsHidTransport : IUpsTransport
{
    /// <summary>How long one query may take before it counts as a communication failure.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    private readonly SafeFileHandle _handle;
    private readonly TimeSpan _timeout;

    // One query at a time. The worker releases it when the Windows call returns, not when the
    // caller gives up waiting, so a hung call can never overlap the next one.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private WindowsHidTransport(UpsDeviceInfo device, SafeFileHandle handle, TimeSpan timeout)
    {
        Device = device;
        _handle = handle;
        _timeout = timeout;
    }

    public UpsDeviceInfo Device { get; }

    /// <summary>Opens a device found by <see cref="WindowsHidDiscovery"/>.</summary>
    /// <exception cref="UpsTransportException">The device could not be opened.</exception>
    public static WindowsHidTransport Open(UpsDeviceInfo device, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(device);

        SafeFileHandle handle = HidDevice.OpenZeroAccess(device.Path);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new UpsTransportException(
                $"Could not open the UPS: {Marshal.GetPInvokeErrorMessage(error)} (error {error}).");
        }

        return new WindowsHidTransport(device, handle, timeout ?? DefaultTimeout);
    }

    public async Task<string> QueryAsync(UpsQuery query, CancellationToken cancellationToken = default)
    {
        // First, so an undefined query value fails before anything touches the device.
        uint index = StringDescriptorIndex.For(query);
        ObjectDisposedException.ThrowIf(_handle.IsClosed, this);

        if (!await _gate.WaitAsync(_timeout, cancellationToken).ConfigureAwait(false))
        {
            throw new UpsTransportException($"The previous query is still running; {query} was not sent.");
        }

        // No cancellation token for Task.Run: a task cancelled before it starts would never
        // run its finally block, and the gate would stay closed forever.
        Task<string> read = Task.Run(() =>
        {
            try
            {
                return ReadIndexedString(index, query);
            }
            finally
            {
                _gate.Release();
            }
        }, CancellationToken.None);

        try
        {
            return await read.WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            throw new UpsTransportException(
                $"The UPS did not answer the {query} query within {_timeout.TotalSeconds:0.#} s.", ex);
        }
    }

    public ValueTask DisposeAsync()
    {
        // SafeHandle counts the native calls that are using it, so a query still in progress
        // finishes first and the handle closes afterwards.
        _handle.Dispose();
        return ValueTask.CompletedTask;
    }

    private string ReadIndexedString(uint index, UpsQuery query)
    {
        Span<char> buffer = stackalloc char[NativeMethods.MaxStringChars];
        if (!NativeMethods.HidD_GetIndexedString(_handle, index, buffer, (uint)(buffer.Length * sizeof(char))))
        {
            int error = Marshal.GetLastPInvokeError();
            throw new UpsTransportException(
                $"The {query} query failed: {Marshal.GetPInvokeErrorMessage(error)} (error {error}).");
        }

        return HidDevice.FromNullTerminated(buffer);
    }
}
