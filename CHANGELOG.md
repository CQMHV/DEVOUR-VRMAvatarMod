# Changelog

## [1.6.0]

- Preview grabs, carries, executions, crawling and endings across seven maps in Model Manager. Choose the original Cultist or a local VRM, then pause, scrub or loop the animation.
- Select **Play full CG** to load the original set and cameras. Choose a player count supported by the ending. Every player uses your preview model. The main menu supports all maps, solo play supports the current map, and multiplayer offers character previews only.
- Match facial expressions and lip sync to capture, execution and defeat where supported by the model.
- Reuse animation resources and character rigs, show loading feedback and reduce redundant monster scans. Full CG previews target 30 FPS and stop redrawing while paused.
- The first map load and long timeline jumps may take time. Physics, sound, lighting and some effects can differ from live gameplay.

## [1.5.0]

- Synchronize avatar selections for up to eight players. All participating clients need the same release for Bolt protocol 7.
- Keep confirmed appearances across lobby and scene transitions, rebind respawned players and share avatar resources within a room.
- Fix the wheelchair enemy's T-pose and oversized seated avatar in the Asylum.
- Bring your own self-contained VRM 1.0 models. No models are included.

## [1.4.0]

- Pin every grabbable spring chain in the lobby. Large sets of pins now sync across multiple messages. Use the same version on all modded clients.
- Zoom with Alt + mouse wheel and hold character facing during Tab orbit. Third person works during carries and executions, pauses for jump scares and stays disabled in VR.
- Preview original monsters and offerings in the in-game idle pose. Detached Carnival doll heads use the selected avatar on the ground and on altars.
- Keep monster and offering animations running through model replacement. Track each rig separately, preserve ragdoll control and improve corpse animation playback in the Slaughterhouse and Purgatory.
- Log scale changes per monster instance to help diagnose unusually small replacements.

## [1.3.1]

- Keep teammate avatars visible when lobby spring updates arrive ahead of the avatar roster. Reordered roster messages can no longer discard a pending pin.
- Keep pins and releases visible while the host confirms them. Right-clicking now pins the strand even if the left button comes up in the same frame.
- At the eight-handle limit, existing pins remain editable. Players can no longer start a ninth grab or take over another player's active drag.

Update the host and guests together. Automated tests covered delayed and reordered messages, pinning and the lobby limit. Live co-op verification is still pending.

## [1.3.0]

- Ignore boss and minion colliders when checking third-person camera clearance. Walls behind crowds still limit camera distance.

- Press F5 while wearing a VRM in a match to toggle the saved third-person setting.
- Tap Tab while stationary in third person to look around without turning the character. Moving or tapping Tab again releases the lock.
- Adjust third-person distance in the camera settings or with the equals and minus keys. The mouse wheel stays available for inventory switching.

## [1.2.0]

### Installation

Close DEVOUR and install both required plugins listed below. Merge the two folders in the ZIP into the game folder. Keep your existing models. Update all participants for protocol 5. The package does not include models or BepInEx.

### Mod settings

- Use **Options → Mod Settings → VRM** from the main menu or during a match. The separate pause panel and shortcut keys have been removed. **Appearance → VRM** still supports previews.
- Keep player previews in Appearance. Manage boss, minion and offering defaults and twelve individual overrides in Mod Settings. Preview local VRMs in the new Model manager before applying them.
- Add the Carnival doll, Town purgatory ghost and experimental Slaughterhouse corpses.
- Move the model tabs clear of the game’s top-right controls. Drag and pin spring bones locally in previews or with other players in the lobby.
- Simulate spring bones in both preview modes, share the VRM instance and prepare idle animations across frames.
- Use localized game map names on every individual target. Opt into in-game idle previews per target.
- Upgrade avatar sharing to protocol 5. Both peers must update. Guests can choose their personal monster models for one round.
- Third person is now a saved setting. Depth fix and fill brightness update during play.
- The interface and configuration descriptions follow all 24 DEVOUR languages. Install [DEVOUR Localization API](https://github.com/CQMHV/DEVOUR-LocalizationAPI/releases/latest) and [DEVOUR Mod Settings Menu](https://github.com/CQMHV/DEVOUR-ModSettingsMenu/releases/latest) with custom page support. Keep each plugin's translation file beside its DLL.

## [1.1.0]

### Voice and expressions

- Local and remote avatars estimate five vowel shapes from DEVOUR voice chat. No extra microphone or network setup is required.
- Avatars without standard VRM blink or vowel bindings can use matching VRChat or MMD shapes.

### Monsters and cutscenes

- Boss and minion outfits now carry into recognized humanoid intros, jump scares and endings.
- Monster avatars follow visible bodies through death and ragdoll transitions. Each avatar mirrors the game's dissolve effect independently when the original shader is available.
- Fixed cases where cutscene outfits disappeared, late intro actors missed their outfits or temporary loading errors prevented remote players and monsters from appearing in VRM.

### Install or update

Close DEVOUR. To update from 1.0.0, replace only **BepInEx/plugins/Devour.VRMAvatarMod/Devour.VRMAvatarMod.dll**. Keep your models and settings. For a first install, follow **README.txt** in the Windows x64 ZIP. Install BepInEx 6 Unity IL2CPP separately and supply your own VRM 1.0 models.

### Test coverage

331 offline checks passed. Live multiplayer lip sync, cinematic timing, ragdoll motion and dissolve rendering still need [in-game testing](https://github.com/CQMHV/DEVOUR-VRMAvatarMod/blob/v1.1.0/TESTING.md).

## [1.0.0]

### Play

- Preview and equip local VRM 1.0 avatars in **Appearance → VRM**. Press **F5** in a match to switch views.
- Choose separate models for humanoid bosses and minions. Guests follow the host by default. **F6** switches to personal monster choices for the round.
- Share model IDs through Photon Bolt. Each participant needs a local copy of the models they want to see.
- Use the depth fix toggle to adjust how hair and other transparent materials appear on your PC.

### Install

Install [BepInEx 6 Unity IL2CPP for Windows x64](https://builds.bepinex.dev/projects/bepinex_be) separately. Download the **win-x64.zip** asset and follow the English or Chinese instructions in **README.txt**. Supply your own self-contained VRM 1.0 files.

### Test coverage

Two players confirmed avatar sharing on an earlier build. The final build still needs a live co-op test, including mixed rooms, captures and defeat scenes. See [test results and limitations](https://github.com/CQMHV/DEVOUR-VRMAvatarMod/blob/v1.0.0/docs/Compatibility.md).
