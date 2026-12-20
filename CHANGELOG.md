# Changelog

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
