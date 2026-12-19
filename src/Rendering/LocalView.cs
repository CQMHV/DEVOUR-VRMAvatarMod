// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct LocalView(bool Show, bool OffsetCamera)
{
    public static LocalView Select(bool lobby, bool hasPlayer, bool emote, bool f5, bool cameraReady)
    {
        if (lobby) return new(true, false);
        if (!hasPlayer) return default;
        // DEVOUR owns the camera during emotes, even when F5 was enabled.
        if (emote) return new(true, false);
        return f5 && cameraReady ? new(true, true) : default;
    }
}
