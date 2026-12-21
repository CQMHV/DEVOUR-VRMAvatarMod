// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using System.Numerics;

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
        var target = new Vector3(1, 1, 0);
        pull.Solve(target);
        check(Vector3.Distance(pull.Points[2], target) < .001f, "reachable target");
        target = new(20, 0, 0);
        pull.Solve(target);
        check(pull.Points[2] == new Vector3(2, 0, 0), "unreachable target preserves length");
        check(!pull.Hold(false, false) && pull.Hold(true, true) && pull.Hold(false, false), "release or pin");
        check(SpringPull.DistanceSquared(new(5, 5), new(2, 4), new(8, 4)) == 1 &&
            SpringPull.DistanceSquared(new(3, 4), default, default) == 25, "screen segment and degenerate hit");
        var constrained = SpringSolver.Constrain(Bone(0, 1) with { Colliders = [0] }, default, Vector3.UnitY,
            1, Vector3.UnitX, 1, [new(new(1, -.05f, 0), new(1, -.05f, 0), .4f)]);
        check(constrained.Y > .1f && Math.Abs(constrained.Length() - 1) < .001f, "held chain respects colliders");
    }
}
