// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Rendering;
using Opsive.UltimateCharacterController.Character;

namespace Opsive.UltimateCharacterController.Character
{
    internal sealed class CharacterLocomotion : UnityEngine.Behaviour
    {
        public bool SmoothGravityYawDelta { get; set; }
    }
}

internal sealed class SessionHelpers
{
    internal static SessionHelpers instance = new();
    internal bool vrMode;
}

internal static class FacingLockTests
{
    internal static void Run(Action<bool, string> check)
    {
        var local = new CharacterLocomotion();
        var other = new CharacterLocomotion();
        void Step(CharacterLocomotion motor, float x, float z, float yaw, float expected, bool snap)
        {
            bool smoothing = motor.SmoothGravityYawDelta;
            FacingLock.BeforeMove(motor, x, z, ref yaw, out bool restore);
            try
            {
                check(yaw == expected && motor.SmoothGravityYawDelta == (smoothing && !snap),
                    $"move {x},{z} yaw {yaw} expected {expected}");
            }
            finally { FacingLock.AfterMove(motor, restore); }
            check(motor.SmoothGravityYawDelta == smoothing, "restore original gravity yaw smoothing");
        }

        foreach (bool smoothing in new[] { false, true })
        foreach (var (x, z) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f), (.3f, -.5f) })
        {
            local.SmoothGravityYawDelta = smoothing;
            FacingLock.Update(local, true, true);
            check(!FacingLock.Active, "do not latch while already moving");
            FacingLock.Update(local, true, false);
            Step(local, 0, 0, 90, 0, false);
            check(!FacingLock.AllowRotation(local) && FacingLock.AllowRotation(other),
                "only block the locked player's final turn");
            Step(other, 1, 0, 42, 42, false);
            FacingLock.Update(local, false, false);
            Step(local, 0, 0, -179, 0, false);
            Step(local, x, z, 180, 180, true);
            check(FacingLock.AllowRotation(local) && !FacingLock.Active, "movement releases on the first step");
            Step(local, 0, 0, 15, 15, false);
        }
        foreach (bool tab in new[] { false, true })
        {
            FacingLock.Update(local, true, false);
            FacingLock.Update(local, tab, !tab);
            FacingLock.Update(local, false, false);
            check(FacingLock.AllowRotation(local), "release before the next rotation callback");
            Step(local, 0, 0, -179.9f, -179.9f, true);
            check(!FacingLock.Active, "second Tab or brief movement tap survives until physics");
        }
        FacingLock.Update(local, true, false);
        FacingLock.Update(other, false, false);
        check(!FacingLock.Active, "replacement player does not inherit a lock");
        FacingLock.Update(local, true, false);
        FacingLock.Clear();
        Step(local, 0, 0, 120, 120, false);
        check(!FacingLock.Active, "camera release cannot leave a pending turn");
        FacingLock.Update(local, true, false);
        SessionHelpers.instance.vrMode = true;
        check(FacingLock.AllowRotation(local), "VR releases the final rotation immediately");
        Step(local, 0, 0, 90, 90, false);
        check(!FacingLock.Active, "VR clears a pending desktop lock");
        SessionHelpers.instance.vrMode = false;
    }
}
