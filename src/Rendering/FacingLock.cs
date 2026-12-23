// SPDX-License-Identifier: AGPL-3.0-only
using Opsive.UltimateCharacterController.Character;

namespace Devour.VRMAvatarMod.Rendering;

// The gameplay camera keeps its own yaw. Combat supplies the full difference
// between camera and body to Move, including the first step after free look.
internal static class FacingLock
{
    private static CharacterLocomotion owner;
    private static bool releasing;
    internal static bool Active => owner != null;

    internal static void Clear()
    {
        owner = null;
        releasing = false;
    }

    internal static void Update(CharacterLocomotion motor, bool tab, bool moving)
    {
        if (!motor || motor != owner) Clear();
        if (!motor) return;
        if (owner)
        {
            // A short tap may finish before the next physics step.
            releasing |= moving || tab;
        }
        else if (tab && !moving) owner = motor;
    }

    // The motor may still apply turn input after Move calculates its yaw.
    // Keep the camera free and release before the first movement step.
    internal static bool AllowRotation(CharacterLocomotion __instance) =>
        owner is null || __instance != owner || releasing || !LocalView.ThirdPersonAvailable;

    internal static void BeforeMove(CharacterLocomotion __instance, float __0, float __1, ref float __2, out bool __state)
    {
        __state = false;
        if (owner is null || __instance != owner) return;
        if (!LocalView.ThirdPersonAvailable)
        {
            Clear();
            return;
        }
        if (!releasing && __0 == 0 && __1 == 0)
        {
            __2 = 0;
            return;
        }

        // Preserve both movement axes and the original yaw. Skip smoothing
        // for this step only, leaving collision and animation to the game.
        Clear();
        if (!__instance.SmoothGravityYawDelta) return;
        __state = true;
        __instance.SmoothGravityYawDelta = false;
    }

    internal static void AfterMove(CharacterLocomotion __instance, bool __state)
    {
        if (__state && __instance) __instance.SmoothGravityYawDelta = true;
    }
}
