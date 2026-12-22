// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct LocalView(bool Show, bool OffsetCamera)
{
    public static bool CanSwitch(bool lobby, bool wearingVrm, bool cameraReady, bool menuOpen) =>
        !lobby && wearingVrm && cameraReady && !menuOpen;

    public static LocalView Select(bool lobby, bool hasPlayer, bool emote, bool thirdPerson, bool cameraReady)
    {
        if (lobby) return new(true, false);
        if (!hasPlayer) return default;
        // DEVOUR owns the camera during emotes, including in third person.
        if (emote) return new(true, false);
        return thirdPerson && cameraReady ? new(true, true) : default;
    }
}
