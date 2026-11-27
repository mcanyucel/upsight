// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Abstractions;

/// <summary>Communication with the UPS failed. This is not a power event.</summary>
public sealed class UpsTransportException : Exception
{
    public UpsTransportException()
    {
    }

    public UpsTransportException(string message)
        : base(message)
    {
    }

    public UpsTransportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
