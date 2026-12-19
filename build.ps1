# SPDX-License-Identifier: AGPL-3.0-only
[CmdletBinding()]
param(
    [string]$GameRoot = $env:DEVOUR_ROOT,
    [string]$Artifacts = (Join-Path $PSScriptRoot 'artifacts'),
    [switch]$TestsOnly,
    [switch]$Package
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Artifacts = [IO.Path]::GetFullPath($Artifacts)
$sample = Join-Path $PSScriptRoot 'sample/Lumen.vrm'
function Invoke-DotNetBuild([string]$Project, [string[]]$Properties) {
    dotnet build (Join-Path $PSScriptRoot $Project) -c Release --artifacts-path $Artifacts --nologo @Properties
    if ($LASTEXITCODE -ne 0) { throw "$Project build failed." }
}

if ($TestsOnly -and $Package) { throw 'Choose either -Package or -TestsOnly.' }
Invoke-DotNetBuild 'tests/CoreTests.csproj' @()
dotnet (Join-Path $Artifacts 'bin/CoreTests/release/CoreTests.dll') $sample
if ($LASTEXITCODE -ne 0) { throw 'VRM tests failed.' }
if ($TestsOnly) { return }
if (!$GameRoot) { throw 'Use -GameRoot with your DEVOUR install or set DEVOUR_ROOT.' }
$game = (Resolve-Path -LiteralPath $GameRoot).Path
if (!(Test-Path -LiteralPath (Join-Path $game 'DEVOUR.exe'))) { throw 'DEVOUR.exe not found.' }
$bep = Join-Path $game 'BepInEx'
Invoke-DotNetBuild 'src/Devour.VRMAvatarMod.csproj' @("-p:BepRoot=$bep")
if (!$Package) { return }
$version = ([xml](Get-Content -LiteralPath "$PSScriptRoot/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$zipPath = Join-Path $Artifacts "DEVOUR-VRMAvatarMod-$version-win-x64.zip"
$dll = 'Devour.VRMAvatarMod.dll'
$files = [ordered]@{
    "BepInEx/plugins/Devour.VRMAvatarMod/$dll" = Join-Path $Artifacts "bin/Devour.VRMAvatarMod/release/$dll"
    'DEVOUR-VRMAvatarMod/Models/Lumen.vrm' = $sample
    'DEVOUR-VRMAvatarMod/README.md' = Join-Path $PSScriptRoot 'README.md'
    'DEVOUR-VRMAvatarMod/README.zh-CN.md' = Join-Path $PSScriptRoot 'README.zh-CN.md'
    'DEVOUR-VRMAvatarMod/TESTING.md' = Join-Path $PSScriptRoot 'TESTING.md'
    'DEVOUR-VRMAvatarMod/CHANGELOG.md' = Join-Path $PSScriptRoot 'CHANGELOG.md'
    'DEVOUR-VRMAvatarMod/NOTICE.md' = Join-Path $PSScriptRoot 'NOTICE.md'
    'DEVOUR-VRMAvatarMod/LICENSE' = Join-Path $PSScriptRoot 'LICENSE'
}
foreach ($path in $files.Values) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $path" }
}
$tempPath = "$zipPath.$([guid]::NewGuid().ToString('N')).tmp"
$zip = [IO.Compression.ZipFile]::Open($tempPath, 'Create')
try {
    foreach ($key in $files.Keys) {
        $entry = $zip.CreateEntry($key)
        $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
        $stream = $entry.Open()
        try {
            $source = [IO.File]::OpenRead($files[$key])
            try { $source.CopyTo($stream) } finally { $source.Dispose() }
        } finally { $stream.Dispose() }
    }
} finally { $zip.Dispose() }
[IO.File]::Move($tempPath, $zipPath, $true)
Get-FileHash -LiteralPath $zipPath -Algorithm SHA256
