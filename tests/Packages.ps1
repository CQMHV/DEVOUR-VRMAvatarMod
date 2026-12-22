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
    'BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.Localization.json'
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
    foreach ($required in @('简体中文', 'English', 'Options > Mod Settings > VRM', '选项 → 模组设置 → VRM',
        'Model manager', '模型管理', 'Camera and rendering', '视角与渲染', 'Devour.LocalizationAPI.dll', 'Devour.ModSettingsMenu.dll',
        'Devour.ModSettingsMenu.Localization.json', $expected[0], $expected[2], $expected[4])) {
        if (!$guide.Contains($required)) { throw "Guide missing $required" }
    }
    $reader = [IO.StreamReader]::new($zip.GetEntry($expected[4]).Open())
    try { $strings = ConvertFrom-Json -AsHashtable -InputObject $reader.ReadToEnd() }
    finally { $reader.Dispose() }
    if ($strings.Count -ne 24) { throw 'Incomplete translations.' }
    foreach ($key in @('page.models', 'tab.boss', 'tab.minion', 'tab.offering', 'action.follow', 'pose.standing', 'pose.idle', 'pose.error', 'model.follow', 'page.display', 'option.third', 'option.distance', 'option.monsters', 'option.light',
        'option.depth', 'action.apply', 'action.equip', 'action.refresh', 'config.third')) {
        if (!$strings.english[$key]) { throw "Missing VRM control $key" }
    }
    foreach ($table in $strings.Values) {
        if (Compare-Object @($strings.english.Keys) @($table.Keys) -CaseSensitive) {
            throw 'Missing translation keys in distribution.'
        }
    }
} finally { $zip.Dispose() }
Write-Host "Verified $name and SHA-256."
