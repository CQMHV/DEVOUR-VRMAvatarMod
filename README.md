# DEVOUR-VRMAvatarMod

[简体中文](README.zh-CN.md) · [Player guide](docs/Play.txt) · [Model format](docs/Models.md) · [Compatibility](docs/Compatibility.md) · [Changelog](CHANGELOG.md) · [Attribution](NOTICE.md)

**1.1.0 · Bring your own self-contained VRM 1.0 model.** Install the loader separately.

Wear a VRM 1.0 avatar in DEVOUR on Windows x64. Preview models in **Appearance → VRM**, equip one, and press **F5** during gameplay to switch between first and third person. Unity Humanoid drives the body, with automatic blinking and SpringBone motion.

In development builds, F5 borrows the native emote light while rendering your avatar. The game controls the light and camera during emotes. Set `NightFill` to `0` in `BepInEx/config/devour.vrmavatarmod.cfg` for scene lighting alone in F5.

In development builds, press **Esc** during a match and use the **VRM** controls on the right. Choose 玩家 (player), 主怪 (boss) or 小怪 (minions). Browse with the arrows and click 应用 (Apply) to save. Item 0 restores the original look. Use 刷新 (Refresh) to rescan local files. Guests following the host can press F6 to use their own monster choices for this round.

## Facial animation

The mod estimates five vowel shapes (`aa`, `ih`, `ou`, `ee`, `oh`) from the spectrum of DEVOUR voice chat. Loudness controls how far the mouth opens. It analyzes the game's capture buffer for your avatar and each remote player's own playback for theirs. It does not open a separate microphone, save audio, send extra network messages or use Discord audio.

Each blink or vowel binding prefers the VRM preset, then VRChat names, then MMD names. Missing vowels stay inactive. Muting a player or losing their audio lets the mouth close. Spectral estimates can vary with the speaker and playback quality. Live multiplayer verification is pending.

## Monster models

In Appearance → VRM, cycle 对象 · 玩家 to 主怪 (boss) or 小怪 (minions), select a model and press 设置. 恢复原版 clears only that target. The preview uses the player rig. Solo players and hosts use their own settings. Guests follow the host by default. Press F6 or click 跟随房主 to use both personal selections for this round. Toggle again to follow the host. Returning to the lobby or disconnecting resets the override. F5 and player outfits are independent.

Only humanoid enemies with matching local files are eligible. Material effects may differ. The network shares IDs only.

Your boss and minion selections also apply to recognized humanoids in intros, jump scares and victory or defeat scenes. Nonhuman forms such as spiders keep their original models.

During death animations the mod follows the visible skeleton and mirrors the game's dissolve effect when available. Ragdoll motion, transparent edges and cinematic timing still need in-game verification.

## Install on Windows x64

Download the Windows x64 ZIP from [GitHub Releases](https://github.com/CQMHV/DEVOUR-VRMAvatarMod/releases/latest) or [Nexus Mods](https://www.nexusmods.com/devour/mods/29). Both sites offer the same manual installation package.

Close the game. Open Steam → DEVOUR → Manage → Browse local files.

1. If needed, install [BepInEx 6 IL2CPP for Windows x64](https://builds.bepinex.dev/projects/bepinex_be), launch the game once and exit. The single-player build was tested with DEVOUR 6.0.37, Unity 2022.3.62f2 and BepInEx 6.0.0-be.794.
2. Extract the win-x64 ZIP beside `DEVOUR.exe`. Merge folders and keep your own models. Copy trusted, self-contained VRM 1.0 files into `DEVOUR-VRMAvatarMod/Models/`.
3. In the VRM tab, click a card to preview it. Choose **穿戴** to equip, **刷新** to rescan or **恢复原版** to clear your selection. Only an equipped model is saved.
4. To uninstall, exit the game and remove `BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll`.

The 深度修复 button in the VRM tab toggles the local depth fix. It defaults to on, applies immediately and saves your choice. Turn it off if hair overlaps incorrectly.

## Co-op

Use this build on the host and each participating client. Keep a local copy of each model you want to see. The host advertises a room-scoped capability in its Photon player properties. It contains a protocol version, channel number, room fingerprint and session nonce. Avatar IDs travel on a dedicated Photon Bolt stream. Model files, paths, names and voice are never sent by the mod.

A client sends only after it recognizes the host's capability. The host relays a roster only to connections that have announced themselves on that stream. Remote avatars follow Bolt entity IDs. A missing model leaves the original visible. With an unmodified host or no matching Photon room information, only local replacement is available. Mixed rooms and voice still require the [live checklist](TESTING.md).

Identical files share an automatic ID regardless of filename. For a fixed ID, give the model its own subfolder with an `avatar.json` file such as `{"id":"studio.robot","model":"Robot.vrm"}`. Use unique IDs without private information.

## Limits

The native pose binding targets Unity 2022.3. Recheck it after game updates. Flashlights may sit near the wrist on some avatars. Standard materials do not reproduce every MToon effect. VR and pet replacement are unsupported.

## Build

Use PowerShell 7 and the .NET 9 SDK. The full build needs the game's generated BepInEx interop assemblies. The standalone tests do not require DEVOUR.

```powershell
./build.ps1 -TestsOnly
./build.ps1 -GameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Devour' -Package
```

The build writes the ZIP and SHA-256 checksum to `artifacts/packages/` and release notes to `artifacts/release-notes.md`. See [LICENSE](LICENSE) for AGPL-3.0-only terms and [NOTICE](NOTICE.md) for credits. This is an unofficial mod.
