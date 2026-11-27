// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

// Everything in this assembly calls Windows APIs. Callers get warning CA1416 unless they
// check OperatingSystem.IsWindows() or are Windows-only themselves.
[assembly: SupportedOSPlatform("windows")]

// Load hid.dll, kernel32.dll and cfgmgr32.dll only from System32, never from the app folder
// or the current directory (DLL planting).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
