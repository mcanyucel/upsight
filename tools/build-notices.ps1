# SPDX-License-Identifier: GPL-3.0-or-later
# Writes the licence notices of every package that ships in the app and the CLI into one file.
# Called by build-installer.ps1 after publishing. The texts come from the NuGet packages; those of
# packages without one are in installer/licenses. A package with neither stops the build.
param([Parameter(Mandatory)][string]$OutFile)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$own = "$root/installer/licenses"

$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $packages)) { throw 'The NuGet package folder was not found.' }
$dotnetLicense = { (Get-ChildItem "$packages/microsoft.netcore.app.runtime.win-x64/$runtimeVersion" -Filter LICENSE.TXT).FullName }

# What the published apps contain: the packages and the .NET runtime, without our own projects.
$shipped = foreach ($name in 'App', 'Cli') {
    $deps = @(Get-ChildItem "$root/src/UPSight.$name/bin/Release" -Recurse -Filter *.deps.json |
        Where-Object { $_.Directory.Name -eq 'win-x64' })
    if ($deps.Count -ne 1) { throw "Expected one win-x64 deps.json for UPSight.$name, found $($deps.Count)." }
    $libraries = (Get-Content $deps[0].FullName -Raw | ConvertFrom-Json).libraries
    $libraries.PSObject.Properties | Where-Object { $_.Value.type -ne 'project' } |
        ForEach-Object { $_.Name -replace '^runtimepack\.', '' }
}
$shipped = $shipped | Sort-Object -Unique
$runtimeVersion = ($shipped | Where-Object { $_ -like 'Microsoft.NETCore.App.Runtime.win-x64/*' }) -replace '.*/', ''
if (-not $runtimeVersion) { throw 'The .NET runtime is missing from the deps.json files.' }

# Packages with the same text share one section.
$sections = [ordered]@{}
foreach ($package in $shipped) {
    $id, $version = $package -split '/'
    $files = @(Get-ChildItem "$packages/$($id.ToLowerInvariant())/$version" -Recurse -File |
        Where-Object { $_.Name -match '^(licen[cs]e|notices?|third-?party-?notices)(\.(txt|md))?$' } |
        ForEach-Object FullName)
    $files += switch -Regex ($id) {
        '^Avalonia\.Angle\.' { break } # has its own
        '^Avalonia(\.|$)' { "$own/Avalonia.txt"; "$own/Avalonia-NOTICE.txt" }
        '^Avalonia\.Fonts\.Inter$' { "$own/Inter.txt" }
        '^Bridgewiz\.AppUpdate' { "$own/Bridgewiz.AppUpdate.txt" }
        '^MicroCom\.' { "$own/MicroCom.txt" }
        '^Tmds\.DBus\.' { "$own/Tmds.DBus.txt" }
        '^SQLitePCLRaw\.' { "$own/SQLitePCLRaw.txt" }
        '^ScottPlot\.Avalonia$' { (Get-ChildItem "$packages/scottplot/$version/Notices" -Filter LICENSE.txt).FullName }
        '^Microsoft\.Windows\.SDK\.NET\.Ref$' { "$own/WindowsSdkNet.txt" }
        '^(Microsoft\.(Data\.Sqlite|Extensions\.)|System\.CommandLine$)' { & $dotnetLicense }
    }
    if ($files.Count -eq 0) { throw "No licence text for ${package}: add one to installer/licenses and tools/build-notices.ps1." }
    foreach ($file in $files) {
        $text = ((Get-Content $file -Raw -Encoding utf8) -replace "`r`n?", "`n").Trim()
        if (-not $sections.Contains($text)) { $sections[$text] = [System.Collections.Generic.List[string]]::new() }
        $sections[$text].Add(($package -replace '/', ' '))
    }
}

$line = '=' * 80
$out = @(
    'UPSight: third-party notices'
    ''
    'UPSight itself is licensed under the GNU General Public License v3.0 or later (LICENSE.txt).'
    'It includes the components below, under their own licences.'
    foreach ($section in $sections.GetEnumerator()) { ''; $line; $section.Value; $line; ''; $section.Key }
) -join "`n"
# With a byte order mark and CRLF, so every Windows editor shows it correctly.
[System.IO.File]::WriteAllText($OutFile, ($out -replace "`n", "`r`n") + "`r`n", [System.Text.UTF8Encoding]::new($true))
"Notices: $($shipped.Count) packages, $($sections.Count) texts."
