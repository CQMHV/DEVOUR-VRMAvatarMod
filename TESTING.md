# Verification

Run ./build.ps1 -TestsOnly in PowerShell 7 with .NET 9. Tests generate fixtures in a temporary directory. No game or avatar download is required.

## Live checklist

Earlier builds passed a two-player test of player avatars. The final build still needs live verification.

1. Start with an empty Models directory. Add two authorized VRM 1.0 models on both PCs and refresh.
2. Equip different models, swap hosts, change scenes, revive and reconnect. Check F5, emotes, pickups and defeat scenes.
3. Test separate boss and minion choices, missing files and the F6 reset on returning to the lobby. Check the depth toggle across a restart.
4. Test mixed rooms and voice with an unmodified guest and host. Share only redacted warnings or errors.
