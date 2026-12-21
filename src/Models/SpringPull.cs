// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;

namespace Devour.VRMAvatarMod.Models;

// One handle per grabbed chain. Positions are world-space, from the fixed root to the held tail.
internal sealed class SpringPull
{
    public readonly int[] Path;
    public readonly Vector3[] Points;
    public readonly float[] Lengths;
    public Vector3 Target;
    public bool Pinned { get; private set; }

    public SpringPull(SpringSegment[] segments, int tip)
    {
        var chain = new List<int> { tip };
        for (int i = tip - 1; i >= 0; i--)
            if (segments[i].Tail == segments[chain[^1]].Head) chain.Add(i);
        chain.Reverse();
        Path = chain.ToArray();
        Points = new Vector3[Path.Length + 1];
        Lengths = new float[Path.Length];
    }

    public bool Hold(bool left, bool rightDown)
    {
        if (rightDown) Pinned = true;
        return left || Pinned;
    }

    // Bounded FABRIK passes. SpringPlayer projects against the model's colliders afterwards.
    public void Solve()
    {
        var root = Points[0];
        float reach = 0;
        foreach (float length in Lengths) reach += length;
        if (Vector3.DistanceSquared(root, Target) >= reach * reach)
        {
            var axis = SpringSolver.Direction(Target - root, Vector3.UnitY);
            for (int i = 0; i < Lengths.Length; i++) Points[i + 1] = Points[i] + axis * Lengths[i];
            return;
        }
        for (int pass = 0; pass < 8; pass++)
        {
            Points[^1] = Target;
            for (int i = Lengths.Length - 1; i >= 0; i--)
                Points[i] = Points[i + 1] + SpringSolver.Direction(Points[i] - Points[i + 1], -Vector3.UnitY) * Lengths[i];
            Points[0] = root;
            for (int i = 0; i < Lengths.Length; i++)
                Points[i + 1] = Points[i] + SpringSolver.Direction(Points[i + 1] - Points[i], Vector3.UnitY) * Lengths[i];
            if (Vector3.DistanceSquared(Target, Points[^1]) < 1e-8f) break;
        }
    }

    public static float DistanceSquared(Vector2 mouse, Vector2 a, Vector2 b)
    {
        var delta = b - a;
        float t = Math.Clamp(Vector2.Dot(mouse - a, delta) / Math.Max(delta.LengthSquared(), 1e-6f), 0, 1);
        return Vector2.DistanceSquared(mouse, a + t * delta);
    }
}
