# SPDX-License-Identifier: GPL-3.0-or-later
# Publishes the app and the CLI (self-contained, win-x64) and builds the installer with Inno Setup 6.
# Usage: pwsh -File tools/build-installer.ps1 [-Iscc <path to ISCC.exe>]
# Output: artifacts/installer/UPSight-<version>-win-x64-setup.exe
param([string]$Iscc)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

if (-not $Iscc) {
    $Iscc = @(
        (Get-Command ISCC.exe -ErrorAction Ignore).Source
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $Iscc) { throw 'Inno Setup 6 was not found. Install it (winget install JRSoftware.InnoSetup) or pass -Iscc.' }
}

$version = dotnet msbuild "$root/src/UPSight.App/UPSight.App.csproj" -getProperty:Version
if ($LASTEXITCODE -ne 0 -or -not $version) { throw 'Could not read the version.' }

# Start clean, so files of an earlier publish never get into the installer.
$publish = "$root/artifacts/publish"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

# One after the other: both build the shared projects.
foreach ($name in 'App', 'Cli') {
    dotnet publish "$root/src/UPSight.$name/UPSight.$name.csproj" -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:DebugType=none -o "$publish/$name"
    if ($LASTEXITCODE -ne 0) { throw "Publishing UPSight.$name failed." }
}

& "$PSScriptRoot/build-notices.ps1" -OutFile "$publish/THIRD-PARTY-NOTICES.txt"

& $Iscc /Qp "/DAppVersion=$version" "$root/installer/UPSight.iss"
if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }

Get-Item "$root/artifacts/installer/UPSight-$version-win-x64-setup.exe" | Select-Object FullName, Length
