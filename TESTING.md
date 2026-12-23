# Verification

## Spring interaction

- Check that the offering tab clears all native top-right buttons at 4:3, 16:9 and ultrawide. In both previews, drag a tail, pin it with right-click, then click it to release. Confirm empty space still rotates the model and controls never grab a bone.
- With a host and two clients using the same models, have one guest drag another guest’s tail. Verify all three see it at different resolutions. Try simultaneous pulls, pins on separate strands, release by a teammate, late join, unequip, disconnect and starting a round. Confirm preview actions stay local and a stock client can join.

## Mod settings

1. Install DEVOUR Localization API, DEVOUR Mod Settings Menu with custom page support and VRM with the matching translation files. Verify **Options → Mod Settings → VRM** on the main menu and in a match. Pausing alone should show only the game UI. Check keyboard, mouse and controller navigation at narrow and wide aspect ratios.
2. Check that every target opens in Standing. Opt into In-game idle and compare the player flashlight pose, each boss, the four supported minions and the doll with their game counterparts. Check framing while rotating crawling actors. In both preview modes, rotate a model with spring bones while paused and watch its hair settle. Cancel a cold load, switch characters rapidly, return to Standing and re-enter the same idle. Watch for pose jumps, leaked objects and slow steps in the log. Verify no action events, sound, AI, player movement or network changes. Return to Standing, switch targets and confirm the preview resets.
   Start with a stock player. Open **Model manager** in the main menu and a paused match. Test drag, zoom, controller focus, rapid thumbnail changes, paging, missing files, refresh and return during a load. Verify no live change or outgoing selection before Apply. Switch targets and reopen after applying. Check preview camera cleanup, voice, flashlight and third person. Hold F5 for one switch, release and press again to switch back. Check the saved menu value after restarting. Confirm F5 has no effect in the lobby, in menus or without a VRM. In third person tap Tab, orbit to the front and check the avatar stays facing the original direction. Try each movement key, a remapped key, a short stick input and a second Tab. Verify immediate turning and normal movement afterward. Check F5, menus and emotes clear the lock. With F5 enabled, orbit and zoom through emotes, a grab, carry, execution, crawl and revival. Check that a jump scare keeps the native close-up and that third person resumes immediately on the carry or execution camera at the saved distance. Verify a remote grab never redirects your camera. Check original intro and ending shots. Start VR with third person saved on. Verify the F5 toggle shows off and the saved distance remains visible. Check that neither row can be changed or reset, F5, Tab and Alt scrolling have no camera effect, and carries keep native framing. Return to desktop and check the saved preference and distance. Test zoom with either Alt key and the wheel, and the distance slider during free look. Verify plain scrolling switches backpack slots and Alt scrolling never switches items. Verify clearance near walls, recovery and persistence after restart.
3. Test category defaults, explicit stock, individual VRMs, reset to inheritance, a default change with overrides in place, protocol 7 peer discovery, missing files and the guest policy reset on returning to the lobby. Check the depth toggle across a restart.
   - At the Inn, watch Zara vomit in the cave. Check that the equipped boss bends with her, that no original body or holiday hat overlaps it at any distance, and that the spider appears without a VRM when she transforms.
   - With a VRM equipped, watch a crawling demon and an Asylum wheelchair inmate move, turn, leave the camera view and return. Check limb motion independently of root movement and wheel rotation. Switch to the original outfit and back while both animation and visibility change.
   - Kill a humanoid demon with UV while a second demon wears the same VRM. Check the fall, resting pose and despawn from both clients. Only the dying actor should dissolve. Watch the hair, tail and transparent edges for incomplete clipping or a flash of the original mesh. Check reverse dissolve and respawn for restored colors and depth.
   - Check Anna's victory animation separately. Compare the direction and timing of the dissolve with the original, including the last frame. Verify that unrelated player outfits stay intact.
   - Check the Farmhouse defeat with Anna and multiple demons. Verify separate poses, no floating horns, and correct player outfits. Repeat with **Mine this round** and with only one enemy category equipped.
   - Check a victory, an intro and a jump scare, including the first visible frame and return to gameplay. Keep the original spiders at the Inn and the scissors in the Carnival balloon scene.
4. Test mixed rooms and voice with an unmodified guest and host. Share only redacted warnings or errors.

## Camera handoffs

- [x] Check crawl control, input lock, local carries, staged cameras and pending defeat in combination. Exercise a late camera change and restore both native transforms.
- [ ] In the Slaughterhouse, orbit while held, during execution and after regaining crawl control. Verify a teammate being carried never moves the local camera and the kitchen ending stays native.


## Room appearance lifecycle

- In a four-player room and an expanded room, leave the host idle for two minutes. Verify unchanged guest models and monster choices. Change a guest model and select stock while the host remains idle.
- Start Asylum with two guests using the same model. Check the lobby, opening, first controllable frame, capture, ending and return. Disconnect one guest and rejoin with another model. The remaining guest must keep their own view.
- Compare the host and guest `[Sync]` transitions. A handle with entity 0 is waiting for a character. Stock is an explicit selection. Missing indicates a model absent from the local catalog. Check that no player names, file paths or account IDs appear in these entries.
