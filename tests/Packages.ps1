# SPDX-License-Identifier: AGPL-3.0-only
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Version
)
$ErrorActionPreference = 'Stop'
$expected = @(
    'BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll'
    'BepInEx/plugins/Devour.VRMAvatarMod/LICENSE'
    'DEVOUR-VRMAvatarMod/Models/'
    'README.txt'
)
$name = "DEVOUR-VRMAvatarMod-$Version-win-x64.zip"
if ([IO.Path]::GetFileName($Archive) -cne $name) { throw 'Incorrect archive name.' }
$hash = (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -LiteralPath "$Archive.sha256" -Raw).TrimEnd() -cne "$hash  $name") {
    throw 'Invalid checksum file.'
}
$zip = [IO.Compression.ZipFile]::OpenRead($Archive)
try {
    if (Compare-Object $expected $zip.Entries.FullName -CaseSensitive) { throw 'Unexpected package contents.' }
    foreach ($entry in $zip.Entries) {
        if (($entry.Length -eq 0) -ne $entry.FullName.EndsWith('/')) { throw "Invalid length for $entry" }
    }
    $reader = [IO.StreamReader]::new($zip.GetEntry('README.txt').Open())
    try { $guide = $reader.ReadToEnd() } finally { $reader.Dispose() }
    foreach ($required in @('简体中文', 'English', 'F5', 'F6', $expected[0], $expected[2])) {
        if (!$guide.Contains($required)) { throw "Guide missing $required" }
    }
} finally { $zip.Dispose() }
Write-Host "Verified $name and SHA-256."
