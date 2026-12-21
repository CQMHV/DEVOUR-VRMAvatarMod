# SPDX-License-Identifier: AGPL-3.0-only
[CmdletBinding()]
param(
    [string]$GameRoot = $env:DEVOUR_ROOT,
    [string]$Artifacts = (Join-Path $PSScriptRoot 'artifacts'),
    [switch]$TestsOnly,
    [switch]$Package,
    [string]$LocalizationApiPath,
    [string]$SettingsMenuPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Artifacts = [IO.Path]::GetFullPath($Artifacts)
function Invoke-DotNetBuild([string]$Project, [string[]]$Properties) {
    dotnet build (Join-Path $PSScriptRoot $Project) -c Release --artifacts-path $Artifacts --nologo @Properties
    if ($LASTEXITCODE -ne 0) { throw "$Project build failed." }
}

if ($TestsOnly -and $Package) { throw 'Choose either -Package or -TestsOnly.' }
Invoke-DotNetBuild 'tests/CoreTests.csproj' @()
dotnet (Join-Path $Artifacts 'bin/CoreTests/release/CoreTests.dll')
if ($LASTEXITCODE -ne 0) { throw 'VRM tests failed.' }
if ($TestsOnly) { return }
if (!$GameRoot) { throw 'Use -GameRoot with your DEVOUR install or set DEVOUR_ROOT.' }
$game = (Resolve-Path -LiteralPath $GameRoot).Path
if (!(Test-Path -LiteralPath (Join-Path $game 'DEVOUR.exe'))) { throw 'DEVOUR.exe not found.' }
$bep = Join-Path $game 'BepInEx'
$buildOptions = @("-p:BepRoot=$bep")
if ($LocalizationApiPath) {
    $api = (Resolve-Path -LiteralPath $LocalizationApiPath).Path
    $buildOptions += "-p:LocalizationApiPath=$api"
}
if ($SettingsMenuPath) {
    $menu = (Resolve-Path -LiteralPath $SettingsMenuPath).Path
    $buildOptions += "-p:SettingsMenuPath=$menu"
}
Invoke-DotNetBuild 'src/Devour.VRMAvatarMod.csproj' $buildOptions
if (!$Package) { return }
$version = ([xml](Get-Content -LiteralPath "$PSScriptRoot/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$notes = & "$PSScriptRoot/Get-ReleaseNotes.ps1" -Version $version
$out = Join-Path $Artifacts 'packages'
[void][IO.Directory]::CreateDirectory($out)
$zipPath = Join-Path $out "DEVOUR-VRMAvatarMod-$version-win-x64.zip"
$plugin = 'BepInEx/plugins/Devour.VRMAvatarMod'
$files = [ordered]@{
    "$plugin/Devour.VRMAvatarMod.dll" = Join-Path $Artifacts 'bin/Devour.VRMAvatarMod/release/Devour.VRMAvatarMod.dll'
    "$plugin/Devour.VRMAvatarMod.Localization.json" = Join-Path $Artifacts 'bin/Devour.VRMAvatarMod/release/Devour.VRMAvatarMod.Localization.json'
    "$plugin/LICENSE" = Join-Path $PSScriptRoot 'LICENSE'
    'README.txt' = Join-Path $PSScriptRoot 'docs/Play.txt'
}
foreach ($path in $files.Values) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $path" }
}
$tempPath = "$zipPath.$([guid]::NewGuid().ToString('N')).tmp"
$zip = [IO.Compression.ZipFile]::Open($tempPath, 'Create')
try {
    $models = $zip.CreateEntry('DEVOUR-VRMAvatarMod/Models/')
    $models.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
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
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$zipPath.sha256" -Value "$hash  $([IO.Path]::GetFileName($zipPath))" -Encoding ascii
Set-Content -LiteralPath "$Artifacts/release-notes.md" -Value $notes -Encoding utf8NoBOM
& "$PSScriptRoot/tests/Packages.ps1" -Archive $zipPath -Version $version
$zipPath
"$zipPath.sha256"
