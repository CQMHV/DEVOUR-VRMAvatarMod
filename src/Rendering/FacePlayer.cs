// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct FaceBinding(Preset Key, float Weight, bool Binary);

internal sealed class FacePlayer
{
    private readonly List<(SkinnedMeshRenderer Skin, FaceBinding[] Shapes, float[] Previous)> targets = new();
    private readonly GameVoice voice = new();
    private bool hasMouth;
    private float delay = 2.5f;
    private readonly MouthMotion motion = new();

    public void Add(SkinnedMeshRenderer skin, FaceBinding[] bindings)
    {
        targets.Add((skin, bindings, new float[bindings.Length]));
        hasMouth |= bindings.Any(b => b.Key >= Preset.Aa);
    }

    public void Animate(CharacterLoader player, float dt, bool reset)
    {
        if (targets.Count == 0) return;
        delay -= dt;
        if (delay < -.2f) delay = 2f + System.Random.Shared.NextSingle() * 3;
        float closed = Mathf.Clamp01(1f - Mathf.Abs(delay + .1f) * 10f);
        var frame = hasMouth && player ? voice.Read(player, reset) : default;
        if (hasMouth) motion.Animate(frame, dt, reset);
        foreach (var (skin, shapes, previous) in targets)
            for (int i = 0; i < shapes.Length; ++i)
            {
                var shape = shapes[i];
                float amount = shape.Key >= Preset.Aa ? motion.Weight(shape.Key) : closed;
                if (shape.Binary) amount = amount >= .5f ? 1 : 0;
                if (previous[i] == amount) continue;
                skin.SetBlendShapeWeight(i, 100 * amount * shape.Weight);
                previous[i] = amount;
            }
    }
}
