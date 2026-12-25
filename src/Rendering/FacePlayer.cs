// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

internal enum PlayerFace { Normal, Frightened, Closed }

internal readonly record struct FaceBinding(Preset Key, float Weight, bool Binary);

internal sealed class FacePlayer
{
    private readonly List<(SkinnedMeshRenderer Skin, FaceBinding[] Shapes, float[] Previous)> targets = new();
    private readonly GameVoice voice = new();
    private bool hasMouth, hasSurprise, wasClosed;
    private float delay = 2.5f;
    private readonly MouthMotion motion = new();

    internal static PlayerFace Live(NolanBehaviour owner)
    {
        if (!owner || !owner.m_Survival || owner.crawlAbility?.IsActive == true) return PlayerFace.Normal;
        return owner.IsBeingHeld() || owner.IsBeingCarried() ? PlayerFace.Frightened : PlayerFace.Normal;
    }

    public void Add(SkinnedMeshRenderer skin, FaceBinding[] bindings)
    {
        targets.Add((skin, bindings, new float[bindings.Length]));
        hasSurprise |= bindings.Any(b => b.Key == Preset.Surprised);
        hasMouth |= bindings.Any(b => b.Key >= Preset.Aa);
    }

    public void Animate(CharacterLoader player, float dt, bool reset, PlayerFace state = PlayerFace.Normal,
        float? previewTime = null)
    {
        if (targets.Count == 0) return;
        bool silent = state == PlayerFace.Closed;
        bool startled = hasSurprise && state == PlayerFace.Frightened;
        if (silent || startled) delay = 2.5f;
        else if (previewTime.HasValue) delay = 2.5f - previewTime.Value % 3.5f;
        else delay -= dt;
        if (!previewTime.HasValue && delay < -.2f) delay = 2f + System.Random.Shared.NextSingle() * 3;
        float closed = silent ? 1 : Math.Clamp(1f - MathF.Abs(delay + .1f) * 10f, 0, 1);
        reset |= silent || wasClosed;
        wasClosed = silent;
        var frame = hasMouth && player && !silent ? voice.Read(player, reset) : default;
        if (hasMouth) motion.Animate(frame, dt, reset);
        foreach (var (skin, shapes, previous) in targets)
            for (int i = 0; i < shapes.Length; ++i)
            {
                var shape = shapes[i];
                float amount = shape.Key switch
                {
                    Preset.Surprised => startled ? 1 : 0,
                    Preset.Blink or Preset.Left or Preset.Right => closed,
                    _ => motion.Weight(shape.Key)
                };
                if (shape.Binary) amount = amount >= .5f ? 1 : 0;
                if (previous[i] == amount) continue;
                skin.SetBlendShapeWeight(i, 100 * amount * shape.Weight);
                previous[i] = amount;
            }
    }
}
