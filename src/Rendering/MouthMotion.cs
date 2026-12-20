// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;

namespace Devour.VRMAvatarMod.Rendering;

internal sealed class MouthMotion
{
    private readonly float[] weights = new float[5];

    public float Weight(Preset vowel) => weights[(int)vowel - (int)Preset.Aa];

    public void Animate(VoiceFrame frame, float dt, bool reset)
    {
        float sum = 0;
        for (int i = 0; i < weights.Length; ++i)
        {
            float target = (int)frame.Vowel == (int)Preset.Aa + i ? frame.Level : 0;
            weights[i] = Step(reset ? 0 : weights[i], target, dt);
            sum += weights[i];
        }
        if (sum > 1)
            for (int i = 0; i < weights.Length; ++i) weights[i] /= sum;
    }

    public static float Level(bool speaking, bool muted, float amplitude) =>
        speaking && !muted && float.IsFinite(amplitude)
            ? MathF.Sqrt(Math.Clamp((amplitude - .003f) / .15f, 0, 1))
            : 0;

    public static float Step(float current, float level, float dt)
    {
        // Open quickly and let the jaw settle between syllables.
        float rate = level > current ? 32 : 18;
        float next = level + (current - level) * MathF.Exp(-rate * Math.Max(dt, 0));
        return MathF.Abs(next - level) < .001f ? level : next;
    }
}
