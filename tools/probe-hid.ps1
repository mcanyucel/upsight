# SPDX-License-Identifier: GPL-3.0-or-later
# UPSight HID probe (prototype). Usage: pwsh -File probe-hid.ps1
# -TryOutputReport is experimental; the reference UPS has no output reports (OutLen=0). See docs/SAFETY.md.
param([switch]$TryOutputReport)
# Read-only probe of the Makelsan UPS (generic HID 0001:0000).
# Only Megatec query commands are used: Q1 (status), I (info), F (rating).
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

public static class Hid {
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    [DllImport("hid.dll", SetLastError=true)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pd);
    [DllImport("hid.dll", SetLastError=true)] public static extern bool HidD_FreePreparsedData(IntPtr pd);
    [DllImport("hid.dll", SetLastError=true)] public static extern int HidP_GetCaps(IntPtr pd, out HIDP_CAPS caps);
    [DllImport("hid.dll", SetLastError=true)] public static extern bool HidD_GetIndexedString(SafeFileHandle h, uint idx, byte[] buf, uint len);
    [DllImport("hid.dll", SetLastError=true)] public static extern bool HidD_GetManufacturerString(SafeFileHandle h, byte[] buf, uint len);
    [DllImport("hid.dll", SetLastError=true)] public static extern bool HidD_GetProductString(SafeFileHandle h, byte[] buf, uint len);
    [DllImport("hid.dll", SetLastError=true)] public static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] buf, uint len);

    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_CAPS {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst=17)] public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
            NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
            NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    public static string Str(byte[] b) {
        string s = Encoding.Unicode.GetString(b);
        int z = s.IndexOf('\0'); return z >= 0 ? s.Substring(0, z) : s;
    }

    // Read input reports until timeout, concatenating payloads
    public static string ReadAll(FileStream fs, int repLen, int totalMs) {
        var sb = new StringBuilder();
        var end = DateTime.Now.AddMilliseconds(totalMs);
        while (DateTime.Now < end) {
            byte[] buf = new byte[repLen];
            Task<int> t = fs.ReadAsync(buf, 0, repLen);
            if (!t.Wait(600)) break;
            int n = t.Result;
            if (n <= 1) continue;
            for (int i = 1; i < n; i++) sb.Append(buf[i] >= 32 && buf[i] < 127 || buf[i] == 13 ? ((char)buf[i]).ToString() : string.Format("<{0:X2}>", buf[i]));
            if (sb.ToString().Contains("\r")) break;
        }
        return sb.ToString();
    }
}
'@

$dev = Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'HID\VID_0001&PID_0000*' } | Select-Object -First 1
if (-not $dev) { 'UPS HID device not found'; exit 1 }
$path = '\\?\' + ($dev.InstanceId -replace '\\', '#') + '#{4d1e55b2-f16f-11cf-88cb-001111000030}'
"Device path: $path"

# 1) Passive info with zero-access handle
$h0 = [Hid]::CreateFile($path, 0, 3, [IntPtr]::Zero, 3, 0, [IntPtr]::Zero)
if ($h0.IsInvalid) { "open(0) failed: $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"; exit 1 }
$pd = [IntPtr]::Zero
[void][Hid]::HidD_GetPreparsedData($h0, [ref]$pd)
$caps = New-Object Hid+HIDP_CAPS
[void][Hid]::HidP_GetCaps($pd, [ref]$caps)
[void][Hid]::HidD_FreePreparsedData($pd)
"Caps: UsagePage=0x{0:X4} Usage=0x{1:X4} InLen={2} OutLen={3} FeatLen={4}" -f $caps.UsagePage, $caps.Usage, $caps.InputReportByteLength, $caps.OutputReportByteLength, $caps.FeatureReportByteLength
$b = New-Object byte[] 256
"Manufacturer: '" + $(if ([Hid]::HidD_GetManufacturerString($h0, $b, 256)) { [Hid]::Str($b) } else { "<none, err $([Runtime.InteropServices.Marshal]::GetLastWin32Error())>" }) + "'"
$b = New-Object byte[] 256
"Product:      '" + $(if ([Hid]::HidD_GetProductString($h0, $b, 256)) { [Hid]::Str($b) } else { "<none, err $([Runtime.InteropServices.Marshal]::GetLastWin32Error())>" }) + "'"

# 2) Krauler/Fabula-style: commands mapped to USB string descriptor indices (query-only: 3=Q1, 12=I, 13=F)
foreach ($pair in @(@(3,'Q1'), @(12,'I'), @(13,'F'))) {
    $b = New-Object byte[] 512
    $ok = [Hid]::HidD_GetIndexedString($h0, [uint32]$pair[0], $b, 512)
    $err = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
    "String idx {0,2} ({1,-2}): {2}" -f $pair[0], $pair[1], $(if ($ok) { "'" + [Hid]::Str($b) + "'" } else { "<fail err $err>" })
}
$h0.Close()

# 3) Cypress-style: send "Q1\r" as an output report, read input reports (only if requested)
if ($TryOutputReport) {
    $h = [Hid]::CreateFile($path, 0xC0000000, 3, [IntPtr]::Zero, 3, 0x40000000, [IntPtr]::Zero)
    if ($h.IsInvalid) { "open(RW) failed: $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"; exit 1 }
    $fs = New-Object IO.FileStream($h, [IO.FileAccess]::ReadWrite, 64, $true)
    $outLen = [int]$caps.OutputReportByteLength
    $inLen = [int]$caps.InputReportByteLength
    foreach ($cmd in 'Q1', 'I', 'F') {
        $bytes = [Text.Encoding]::ASCII.GetBytes("$cmd`r")
        $rep = New-Object byte[] $outLen   # byte 0 = report ID 0
        [Array]::Copy($bytes, 0, $rep, 1, [Math]::Min($bytes.Length, $outLen - 1))
        $ok = [Hid]::HidD_SetOutputReport($h, $rep, $outLen)
        $err = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
        $resp = if ($inLen -gt 0) { [Hid]::ReadAll($fs, $inLen, 3000) } else { '' }
        "OutReport {0,-2}: sent={1} (err {2}) reply='{3}'" -f $cmd, $ok, $err, $resp
    }
    $fs.Close()
}
