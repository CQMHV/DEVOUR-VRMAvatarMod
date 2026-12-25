// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.UI;

internal struct StockFrame
{
    // A single 2.7 x 3.6 m window at 3:4, with room above Kai's 2.58 m head joint.
    internal const float HalfHeight = 1.8f;
    // VRM previews normalize the mesh top to 1.8 m in the bind pose.
    internal static float Headroom(float top, float head) =>
        MathF.Max(0f, (top - head) * (1.8f / top)) + .08f;

    private Vector3 low, high;
    private bool sampled;

    internal void Include(Vector3 p)
    {
        if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z)) return;
        if (!sampled)
        {
            low = high = p;
            sampled = true;
            return;
        }
        low = new(MathF.Min(low.x, p.x), MathF.Min(low.y, p.y), MathF.Min(low.z, p.z));
        high = new(MathF.Max(high.x, p.x), MathF.Max(high.y, p.y), MathF.Max(high.z, p.z));
    }

    internal Vector3 Center => sampled ? (low + high) * .5f
        : throw new InvalidDataException("No valid original preview bones.");
}
