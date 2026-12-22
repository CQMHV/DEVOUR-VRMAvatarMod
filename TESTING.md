# Verification

## Spring interaction

- Check that the offering tab clears all native top-right buttons at 4:3, 16:9 and ultrawide. In both previews, drag a tail, pin it with right-click, then click it to release. Confirm empty space still rotates the model and controls never grab a bone.
- With a host and two clients using the same models, have one guest drag another guest’s tail. Verify all three see it at different resolutions. Try simultaneous pulls, pins on separate strands, release by a teammate, late join, unequip, disconnect and starting a round. Confirm preview actions stay local and a stock client can join.

## Mod settings

1. Install DEVOUR Localization API, DEVOUR Mod Settings Menu with custom page support and VRM with the matching translation files. Verify **Options → Mod Settings → VRM** on the main menu and in a match. Pausing alone should show only the game UI. Check keyboard, mouse and controller navigation at narrow and wide aspect ratios.
2. Check that every target opens in Standing. Opt into In-game idle and compare the player flashlight pose, each boss, the four supported minions and the doll with their game counterparts. Check framing while rotating crawling actors. In both preview modes, rotate a model with spring bones while paused and watch its hair settle. Cancel a cold load, switch characters rapidly, return to Standing and re-enter the same idle. Watch for pose jumps, leaked objects and slow steps in the log. Verify no action events, sound, AI, player movement or network changes. Return to Standing, switch targets and confirm the preview resets.
   Start with a stock player. Open **Model manager** in the main menu and a paused match. Test drag, zoom, controller focus, rapid thumbnail changes, paging, missing files, refresh and return during a load. Verify no live change or outgoing selection before Apply. Switch targets and reopen after applying. Check preview camera cleanup, voice, flashlight and third person. Hold F5 for one switch, release and press again to switch back. Check the saved menu value after restarting. Confirm F5 has no effect in the lobby, in menus or without a VRM.
3. Test category defaults, explicit stock, individual VRMs, reset to inheritance, a default change with overrides in place, protocol 5 peer discovery, missing files and the guest policy reset on returning to the lobby. Check the depth toggle across a restart.
   - At the Inn, watch Zara vomit in the cave. Check that the equipped boss bends with her, that no original body or holiday hat overlaps it at any distance, and that the spider appears without a VRM when she transforms.
   - Kill a humanoid demon with UV while a second demon wears the same VRM. Check the fall, resting pose and despawn from both clients. Only the dying actor should dissolve. Watch the hair, tail and transparent edges for incomplete clipping or a flash of the original mesh. Check reverse dissolve and respawn for restored colors and depth.
   - Check Anna's victory animation separately. Compare the direction and timing of the dissolve with the original, including the last frame. Verify that unrelated player outfits stay intact.
   - Check the Farmhouse defeat with Anna and multiple demons. Verify separate poses, no floating horns, and correct player outfits. Repeat with **Mine this round** and with only one enemy category equipped.
   - Check a victory, an intro and a jump scare, including the first visible frame and return to gameplay. Keep the original spiders at the Inn and the scissors in the Carnival balloon scene.
4. Test mixed rooms and voice with an unmodified guest and host. Share only redacted warnings or errors.
