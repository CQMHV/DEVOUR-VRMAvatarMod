# DEVOUR-VRMAvatarMod

[简体中文](README.zh-CN.md) · [Co-op test plan](TESTING.md) · [Changelog](CHANGELOG.md) · [Attribution](NOTICE.md)

**Multiplayer testing in progress.** The local-only 1.0.0 release has been withdrawn. Please wait for a verified two-player build before distributing the mod.

Wear a VRM 1.0 avatar in DEVOUR on Windows x64. Preview models in **Appearance → VRM**, equip one, and press **F5** during gameplay to switch between first and third person. Unity Humanoid drives the body, with automatic blinking and SpringBone motion.

## Install a test build

1. Install [BepInEx 6 IL2CPP for Windows x64](https://builds.bepinex.dev/projects/bepinex_be), launch the game once and exit. The single-player build was tested with DEVOUR 6.0.37, Unity 2022.3.62f2 and BepInEx 6.0.0-be.794.
2. Extract the test ZIP beside `DEVOUR.exe`. Merge folders and keep your own models. Try the included Lumen robot or copy trusted, self-contained VRM 1.0 files into `DEVOUR-VRMAvatarMod/Models/`.
3. In the VRM tab, click a card to preview it. Choose **穿戴** to equip, **刷新** to rescan or **恢复原版** to clear your selection. Only an equipped model is saved.
4. To uninstall, exit the game and remove `BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll`.

## Co-op test goals

Use the same test build on both PCs. Each PC needs a local copy of each model it should display. When the game provides a shared Steam lobby, the test build writes your equipped model ID to your own lobby member data. Lobby members can read that ID. No model files, paths or voice data are sent. Equipping the original clears the field. The mod matches a remote character by its game-provided Steam identity and connection number. Sessions without a shared Steam lobby have no avatar sync. A missing or ambiguous model should leave the original character visible. See the [two-player checklist](TESTING.md) before reporting results.

Identical files share an automatic ID regardless of filename. For a fixed ID, give the model its own subfolder with an `avatar.json` file such as `{"id":"studio.robot","model":"Robot.vrm"}`. Use unique IDs without private information.

## Limits

The native pose binding targets Unity 2022.3. Recheck it after game updates. Flashlights may sit near the wrist on some avatars. Standard materials do not reproduce every MToon effect. VR, pet replacement and voice lip sync are unsupported.

## Build

Use PowerShell 7 and the .NET 9 SDK. The full build needs the game's generated BepInEx interop assemblies. The standalone tests do not require DEVOUR.

```powershell
./build.ps1 -TestsOnly
./build.ps1 -GameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Devour' -Package
```

The build writes to `artifacts/`. See [LICENSE](LICENSE) for AGPL-3.0-only terms and [NOTICE](NOTICE.md) for credits. This is an unofficial mod.
