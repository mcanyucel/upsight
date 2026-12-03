// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

// Everything in this assembly calls Windows APIs.
[assembly: SupportedOSPlatform("windows")]

// Load advapi32.dll, kernel32.dll and powrprof.dll only from System32 (DLL planting).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
