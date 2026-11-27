// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Cli;

/// <summary>Process exit codes, so scripts can tell what happened.</summary>
internal static class ExitCodes
{
    public const int Ok = 0;
    public const int Failed = 1;   // no UPS found, or it did not answer
    public const int Usage = 2;    // bad command line or unsupported OS
}
