# Verification

In a match, open Esc with a stock character. Check the right-side VRM controls at narrow and wide aspect ratios. Browse, resume without applying, reopen and confirm the original choice. Equip a model, use F5, switch models and restore item 0. Check that options and confirmation dialogs hide the controls. Refresh the catalog after adding a file. In co-op verify both player IDs, host monster changes and the guest's personal override, then return to the lobby and verify saved choices.

Run ./build.ps1 -TestsOnly in PowerShell 7 with .NET 9. Tests generate fixtures in a temporary directory. No game or avatar download is required.

The scene tests run the production player and monster managers with simulated Unity objects, network state and time. They exercise failed bindings, delayed intros, cutscene visibility, owner removal, connection reuse and scene cleanup. Rendering, native pose handles and game callbacks still need live checks.

## Live checklist

- In a two-player lobby and match, alternate sustained A, I, U, E and O sounds at similar volume. Check that the mouth changes shape on the remote avatar and in local F5 view. Speak different vowels simultaneously to check isolation. Repeat after an emote or reconnect. Verify push-to-talk release and local mute close the correct mouth. Confirm blinks still work during speech and preview and monster models stay silent.

Earlier builds passed a two-player test of player avatars. The final build still needs live verification.

1. Start with an empty Models directory. Add two authorized VRM 1.0 models on both PCs and refresh.
2. Equip different models, swap hosts, change scenes, revive and reconnect. Check F5, emotes, pickups and defeat scenes.
   - In a dark room, compare F5 with a native emote. Back up against a wall, start an emote, toggle F5 during it and return to first person. Check that no light remains. Repeat with NightFill set to 0 to check scene-only F5 lighting.
   - Watch a teammate get grabbed with F5 off. Check the Slaughterhouse floor and vent executions, including the transition to purgatory. Repeat in the Town, Inn, Manor, Carnival, Farmhouse and Asylum. Swap victims and host roles. The outfit should stay with the visible victim until release, without a flash of the original outfit or a duplicate after revival.
3. Test separate boss and minion choices, missing files and the F6 reset on returning to the lobby. Check the depth toggle across a restart.
   - At the Inn, watch Zara vomit in the cave. Check that the equipped boss bends with her, that no original body or holiday hat overlaps it at any distance, and that the spider appears without a VRM when she transforms.
   - Kill a humanoid demon with UV while a second demon wears the same VRM. Check the fall, resting pose and despawn from both clients. Only the dying actor should dissolve. Watch the hair, tail and transparent edges for incomplete clipping or a flash of the original mesh. Check reverse dissolve and respawn for restored colors and depth.
   - Check Anna's victory animation separately. Compare the direction and timing of the dissolve with the original, including the last frame. Verify that unrelated player outfits stay intact.
   - Check the Farmhouse defeat with Anna and multiple demons. Verify separate poses, no floating horns, and correct player outfits. Repeat with F6 and with only one enemy category equipped.
   - Check a victory, an intro and a jump scare, including the first visible frame and return to gameplay. Keep the original spiders at the Inn and the scissors in the Carnival balloon scene.
4. Test mixed rooms and voice with an unmodified guest and host. Share only redacted warnings or errors.
