# DEVOUR-VRMAvatarMod

[简体中文](README.zh-CN.md) · [Player guide](docs/Play.txt) · [Model format](docs/Models.md) · [Compatibility](docs/Compatibility.md) · [Changelog](CHANGELOG.md) · [Attribution](NOTICE.md)

**1.6.0 · Bring your own self-contained VRM 1.0 model.** Install the loader separately.

Version 1.6.0 adds map-specific animations and full CG previews in Model Manager. Full CG playback targets 30 FPS and stops rendering while paused. Avatar synchronization is available for up to eight players. Use this version on every participating client.

Wear a VRM 1.0 avatar in DEVOUR on Windows x64. Preview your player in **Appearance → VRM** and select **Equip** to save.

## Required plugins and settings

Install [DEVOUR Localization API](https://github.com/CQMHV/DEVOUR-LocalizationAPI) and [DEVOUR Mod Settings Menu](https://github.com/CQMHV/DEVOUR-ModSettingsMenu) with custom page support. Place one copy each of `Devour.LocalizationAPI.dll`, `Devour.ModSettingsMenu.dll` and `Devour.ModSettingsMenu.Localization.json` in `BepInEx/plugins/`. Keep `Devour.VRMAvatarMod.Localization.json` beside the VRM DLL. The interface and configuration descriptions follow all 24 DEVOUR languages. Missing translations use English.

Open **Options → Mod Settings → VRM** from the main menu or during a match.

- **Model manager** lets you select a target and a thumbnail. Drag away from spring bones to rotate, scroll to zoom or use the buttons under the preview. Select **Apply** to save. Leaving or changing targets discards unconfirmed changes. Use **Refresh** after adding files.
- In **Model manager**, **Appearance → VRM** and the lobby, drag a spring bone with the left mouse button. Right-click while dragging to pin it. Click the pinned bone again to release it, or drag it to a new position. Movement stays within the chain’s reach.
- Previews are local. In a multiplayer lobby you can pull a teammate’s hair, tail or other VRM spring bones. The host and participating players need the same build and models. The host shares the target avatar, chain, action and relative position, splitting updates across messages as needed. You can pin every grabbable chain without releasing earlier pins. Starting a match clears them.
- Each target starts in **Standing**. Select **In-game idle** to reveal its animation. On category defaults, the arrows cycle through the applicable characters. These preview controls never change your equipped models.
- Choose a VRM or **Original** on the player tab to preview capture, carrying, execution, crawling, victory or defeat. Original shows the base Cultist robe on the player rig, independent of your equipped outfit. Use the arrows to change maps. Numbers distinguish variants. The ending preview shows one player only. Seat changes the animation being viewed. Player count applies only to full cutscenes. Ending clips are read on demand from the installed Windows game files into memory, including from the main menu. Drag the timeline to pause and inspect a frame. Use Play to resume. Capture, execution and ending sequences stop on the last frame. Idle, carrying and crawling repeat by default. Loop changes playback for the current sequence.
- Select a victory or defeat. Use **Players** at the bottom right to cycle from one player (the default) up to the number of player tracks in that ending. The full scene fills tracks in order from player 1, all using the current VRM or original outfit. The player slot on the left only affects the character preview. Choose **Play full cutscene** to see the original set and camera shots. From the main menu this loads the corresponding map separately and may take a while. In solo play only the current map is available. Multiplayer keeps character previews only. **Back to character** restores your previous position. Full previews replay local events such as animal arrivals, blood effects, fire and mirror shots. The preview reads local cues from the original Timeline without starting match results. Balloon ropes, ghost movement and the saloon and grave ragdolls run in a separate physics scene. Seeking backwards reuses recorded poses. Jumping ahead for the first time can take longer while the simulation catches up. Physics, audio, lighting, some scripted actions and the timing of effects may differ from gameplay, especially when seeking.
- **Camera and rendering** saves **Third person** (off by default), **Depth fix** (on) and **Fill brightness** (0 to 0.4, default 0.08). In VR, the third-person toggle and distance slider stay visible but are disabled. Your desktop preferences are preserved. While wearing a VRM in a desktop match, press **F5** to switch between first and third person. The shortcut updates the same saved setting as the menu. In third person, stand still and tap **Tab** to hold your facing direction while looking around. Move or tap **Tab** again to turn toward the camera heading. Hold **Alt** and scroll up to zoom in or down to zoom out by 0.25 m per notch, including during free look. **Third-person distance** adjusts the saved offset from 0.8 to 6 m in 0.05 m steps (default 3.05 m). Walls shorten it temporarily. The camera borrows the emote light for the avatar. Choose 0 for scene lighting alone. During emotes the game controls the light. With F5 enabled you can orbit with the mouse and zoom during emotes, grabs, carries, executions and downed movement. Jump scares keep their original close-up. Third person resumes automatically afterward. Intro and ending cinematics retain their original cameras.
- **Reset all mod settings** restores the player and category defaults to Original, clears individual overrides and resets camera, rendering and guest preferences. Your files stay on disk.

## Facial animation

The mod estimates five vowel shapes from the spectrum of the local voice capture and individual remote playback streams. It uses the game's existing voice system without recording audio or adding voice messages. External calls such as Discord are outside its scope. Standard VRM blink and vowel expressions take precedence over VRChat and MMD blend shapes. Silence or unavailable audio closes the mouth.

## Monsters and offerings

In **Mod Settings → VRM → Model manager**, choose Bosses, Minions or Offerings. Select a category default or a specific target on the left. For an individual target, choose **Use default**, **Original** or a VRM and select **Apply**.

The Town ghosts and Slaughterhouse bone monsters share their respective choices with their purgatory variants. Bone monsters use an experimental Humanoid built from the prefab. The Carnival doll is the first supported offering. Loose heads and the head on the altar use the selected doll model’s head mesh. The headless body keeps its doll outfit. Map names follow the in-game map picker. Each specific target uses one representative idle, without attacks or scripted events. Original monsters and offerings are shown only in the in-game idle preview. Standing mode keeps them hidden.

Guests follow the host unless they choose **Camera and rendering → Monster and offering models → Mine this round**. Returning to the lobby or disconnecting restores **Follow host**. Protocol 7 requires both players to update for player, monster and offering synchronization. The host sends defaults and overrides for the current scene.

Only humanoid actors with matching local files are eligible. Material effects may differ. The network shares IDs only.

Your boss and minion selections also apply to recognized humanoids in intros, jump scares and victory or defeat scenes. Nonhuman forms such as spiders keep their original models.

During death animations the mod follows the visible skeleton and mirrors the game's dissolve effect when available. Ragdoll motion, transparent edges and cinematic timing still need in-game verification.

## Install on Windows x64

Download the Windows x64 ZIP from [GitHub Releases](https://github.com/CQMHV/DEVOUR-VRMAvatarMod/releases/latest). Version 1.6.0 is available only on GitHub. [Nexus Mods](https://www.nexusmods.com/devour/mods/29) offers an older version.

Close the game. Open Steam → DEVOUR → Manage → Browse local files.

1. If needed, install [BepInEx 6 IL2CPP for Windows x64](https://builds.bepinex.dev/projects/bepinex_be), launch the game once and exit. The single-player build was tested with DEVOUR 6.0.37, Unity 2022.3.62f2 and BepInEx 6.0.0-be.794.
2. Extract the win-x64 ZIP beside `DEVOUR.exe`. Merge folders and keep your own models. Copy trusted, self-contained VRM 1.0 files into `DEVOUR-VRMAvatarMod/Models/`.
3. In the VRM tab, click a card to preview it. Choose **Equip** (穿戴) to wear it, **Refresh** (刷新) to rescan or **Restore** (恢复原版) to clear your selection. Only an equipped model is saved.
4. To uninstall, exit the game and remove `BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll`. Remove its translation JSON as well. Keep shared dependencies used by other mods.

The **Depth fix** (深度修复) button in the VRM tab toggles the local depth fix. It defaults to on, applies immediately and saves your choice. Turn it off if hair overlaps incorrectly.

## Co-op

Use this build on the host and each participating client. Keep a local copy of each model you want to see. The host advertises a room-scoped capability in its Photon player properties. It contains a protocol version, channel number, room fingerprint and session nonce. Avatar IDs travel on a dedicated Photon Bolt stream. Model files, paths, names and voice are never sent by the mod.

A client sends only after it recognizes the host's capability. The host relays a roster only to connections that have announced themselves on that stream. Each confirmed connection has a room-local handle. Its selection survives idle periods and scene changes. A new character can reuse the selection after the game confirms its identity. Selecting the stock outfit or leaving the room clears the replacement. A missing model leaves the original visible. With an unmodified host or no matching Photon room information, only local replacement is available. Mixed rooms and voice still require the [live checklist](TESTING.md).

Identical files share an automatic ID regardless of filename. For a fixed ID, give the model its own subfolder with an `avatar.json` file such as `{"id":"studio.robot","model":"Robot.vrm"}`. Use unique IDs without private information.

## Limits

The native pose binding targets Unity 2022.3. Recheck it after game updates. Flashlights may sit near the wrist on some avatars. Standard materials do not reproduce every MToon effect. VR and pet replacement are unsupported.

## Build

Use PowerShell 7 and the .NET 9 SDK. The full build needs the game's generated BepInEx interop assemblies and both dependency DLLs in `BepInEx/plugins/`. Use `-LocalizationApiPath` and `-SettingsMenuPath` for DLLs built elsewhere. The standalone tests do not require DEVOUR.

```powershell
./build.ps1 -TestsOnly
./build.ps1 -GameRoot 'C:\Program Files (x86)\Steam\steamapps\common\Devour' -Package
```

The build writes the ZIP and SHA-256 checksum to `artifacts/packages/` and release notes to `artifacts/release-notes.md`. See [LICENSE](LICENSE) for AGPL-3.0-only terms and [NOTICE](NOTICE.md) for credits. This is an unofficial mod.
