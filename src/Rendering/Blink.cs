// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct FaceBinding(float Weight, bool Binary);

internal sealed class Blink
{
    private readonly List<(SkinnedMeshRenderer Skin, FaceBinding[] Shapes)> targets = new();
    private float delay = 2.5f;
    private float previous;

    public void Add(SkinnedMeshRenderer skin, FaceBinding[] bindings) => targets.Add((skin, bindings));

    public void Animate(float dt)
    {
        if (targets.Count == 0) return;
        delay -= dt;
        if (delay < -.2f) delay = 2f + System.Random.Shared.NextSingle() * 3;
        float closed = Mathf.Clamp01(1f - Mathf.Abs(delay + .1f) * 10f);
        if (closed == previous) return;
        previous = closed;
        foreach (var (skin, shapes) in targets)
            for (int i = 0; i < shapes.Length; ++i)
            {
                float amount = shapes[i].Binary ? (closed >= .5f ? 1 : 0) : closed;
                skin.SetBlendShapeWeight(i, 100 * amount * shapes[i].Weight);
            }
    }
}
