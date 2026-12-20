# Verification

Run ./build.ps1 -TestsOnly in PowerShell 7 with .NET 9. Tests generate fixtures in a temporary directory. No game or avatar download is required.

The scene tests run the production player and monster managers with simulated Unity objects, network state and time. They exercise failed bindings, delayed intros, cutscene visibility, owner removal, connection reuse and scene cleanup. Rendering, native pose handles and game callbacks still need live checks.

## Live checklist

- In a two-player lobby and match, alternate sustained A, I, U, E and O sounds at similar volume. Check that the mouth changes shape on the remote avatar and in local F5 view. Speak different vowels simultaneously to check isolation. Repeat after an emote or reconnect. Verify push-to-talk release and local mute close the correct mouth. Confirm blinks still work during speech and preview and monster models stay silent.

Earlier builds passed a two-player test of player avatars. The final build still needs live verification.

1. Start with an empty Models directory. Add two authorized VRM 1.0 models on both PCs and refresh.
2. Equip different models, swap hosts, change scenes, revive and reconnect. Check F5, emotes, pickups and defeat scenes.
3. Test separate boss and minion choices, missing files and the F6 reset on returning to the lobby. Check the depth toggle across a restart.
   - Kill a humanoid demon with UV. Check the fall, resting pose and despawn from both clients. Check the boss during the victory animation separately.
   - Check the Farmhouse defeat with Anna and multiple demons. Verify separate poses, no floating horns, and correct player outfits. Repeat with F6 and with only one enemy category equipped.
   - Check a victory, an intro and a jump scare, including the first visible frame and return to gameplay. Keep the original spiders at the Inn and the scissors in the Carnival balloon scene.
4. Test mixed rooms and voice with an unmodified guest and host. Share only redacted warnings or errors.
