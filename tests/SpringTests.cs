// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using System.Numerics;
using Devour.VRMAvatarMod.Rendering;
using Input = UnityEngine.Input;

internal static class SpringTests
{
    public static void Run(Action<bool, string> check)
    {
        SpringSegment Bone(int a, int b) => new(a, b, -1, 0, 1, .4f, default, []);
        var pull = new SpringPull([Bone(0, 2), Bone(1, 4), Bone(2, 7)], 2);
        check(pull.Path.SequenceEqual(new[] { 0, 2 }), "follow one interleaved strand");
        pull.Lengths[0] = pull.Lengths[1] = 1;
        pull.Points[1] = Vector3.UnitY;
        pull.Points[2] = Vector3.UnitY * 2;
        pull.Target = new(1, 1, 0);
        pull.Solve();
        check(Vector3.Distance(pull.Points[2], pull.Target) < .001f, "reachable target");
        pull.Target = new(20, 0, 0);
        pull.Solve();
        check(pull.Points[2] == new Vector3(2, 0, 0), "unreachable target preserves length");
        check(!pull.Hold(false, false) && pull.Hold(true, true) && pull.Hold(false, false), "release or pin");
        check(SpringPull.DistanceSquared(new(5, 5), new(2, 4), new(8, 4)) == 1 &&
            SpringPull.DistanceSquared(new(3, 4), default, default) == 25, "screen segment and degenerate hit");
        var constrained = SpringSolver.Constrain(Bone(0, 1) with { Colliders = [0] }, default, Vector3.UnitY,
            1, Vector3.UnitX, 1, [new(new(1, -.05f, 0), new(1, -.05f, 0), .4f)]);
        check(constrained.Y > .1f && Math.Abs(constrained.Length() - 1) < .001f, "held chain respects colliders");

        var pointer = new SpringPointer();
        var camera = new UnityEngine.Camera();
        var near = new SpringPlayer(102, 1);
        var far = new SpringPlayer(103, 2);
        bool Mouse(float x, bool down, bool left, bool pin = false, bool blocked = false)
        {
            Input.mousePosition = new(x, 170);
            (Input.Down, Input.Left, Input.Pin) = (down, left, pin);
            near.Applied = far.Applied = null;
            pointer.Add(far);
            pointer.Add(near);
            bool captured = pointer.Tick(camera, new(100, 50, 200, 200), blocked);
            pointer.Apply();
            return captured;
        }
        check(!Mouse(125, true, true), "empty area leaves rotation available");
        check(!Mouse(200, true, true, blocked: true), "UI blocks grab");
        check(Mouse(200, true, true) && near.Applied != null && far.Applied == null, "frontmost projected tip");
        Mouse(240, false, true, true);
        Mouse(215, false, false);
        check(near.Applied?.Target == new Vector3(.7f, .6f, 1), "right click pins at original depth");
        Mouse(200, true, true);
        Mouse(200, false, false);
        check(near.Applied == null, "tap pin to release");
        Mouse(200, true, true);
        Mouse(240, false, true, true);
        pointer.Clear();
        Mouse(200, false, false);
        check(near.Applied == null, "no handle across previews");
    }
}
