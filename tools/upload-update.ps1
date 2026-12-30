# SPDX-License-Identifier: GPL-3.0-or-later
# Uploads the installer built by build-installer.ps1 to the update server (app-update-server), then
# checks that the server recorded the same SHA-256. Installed copies that check for updates offer it
# at their next start, so upload only what is meant for everyone.
# The server's API key comes from the AUS_API_KEY environment variable.
# Usage: pwsh -File tools/upload-update.ps1 -Notes "..." | -NotesFile notes.txt [-Server <url>]
param(
    [string]$Notes = '', # shown in the update dialog, as plain text
    [string]$NotesFile = '',
    [string]$Server = 'https://software.mustafacanyucel.com'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

$version = dotnet msbuild "$root/src/UPSight.App/UPSight.App.csproj" -getProperty:Version
if ($LASTEXITCODE -ne 0 -or -not $version) { throw 'Could not read the version.' }
$file = "$root/artifacts/installer/UPSight-$version-win-x64-setup.exe"
if (-not (Test-Path $file)) { throw "$file is missing. Build it first: tools/build-installer.ps1" }

if ($NotesFile) { $Notes = (Get-Content $NotesFile -Raw).Trim() }
if (-not $Notes) { throw 'Pass -Notes or -NotesFile with the release notes; the update dialog shows them.' }
if (-not $env:AUS_API_KEY) { throw "Set AUS_API_KEY to the update server's API key." }

$hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
$form = @{ appName = 'UPSight'; version = $version; notes = $Notes; updateFile = Get-Item $file } # the name in AppInfo.cs
$uploaded = Invoke-RestMethod -Method Post -Uri "$($Server.TrimEnd('/'))/api/update/upload" `
    -Headers @{ 'X-API-Key' = $env:AUS_API_KEY } -Form $form
if ($uploaded.sha256Hash -ne $hash) {
    throw "The server recorded SHA-256 $($uploaded.sha256Hash), not ${hash}: the upload was damaged. Upload again."
}
"Uploaded UPSight $($uploaded.versionString)."
