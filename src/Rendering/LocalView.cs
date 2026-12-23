// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct LocalView(bool Show, bool OffsetCamera)
{
    // A VR session also renders mono cameras during scripted sequences.
    public static bool ThirdPersonAvailable => SessionHelpers.instance?.vrMode == false;

    public static bool CanSwitch(bool lobby, bool wearingVrm, bool cameraReady, bool menuOpen) =>
        ThirdPersonAvailable && !lobby && wearingVrm && cameraReady && !menuOpen;

    public static LocalView Select(bool lobby, bool hasPlayer, bool emote, bool thirdPerson, bool cameraReady)
    {
        if (lobby) return new(true, false);
        if (!hasPlayer) return default;
        if (thirdPerson && !ThirdPersonAvailable) thirdPerson = false;
        if (emote && !(thirdPerson && cameraReady)) return new(true, false);
        return thirdPerson && cameraReady ? new(true, true) : default;
    }
}
