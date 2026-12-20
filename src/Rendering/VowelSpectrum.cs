// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;
using Devour.VRMAvatarMod.Models;

namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct VoiceFrame(Preset Vowel, float Level);

internal sealed class VowelSpectrum
{
    public const int Size = 2048;
    private static readonly Complex[] Roots = Enumerable.Range(0, Size / 2)
        .Select(i => Complex.FromPolarCoordinates(1, -2 * Math.PI * i / Size)).ToArray();
    private static readonly float[] Window = Enumerable.Range(0, Size)
        .Select(i => .5f - .5f * MathF.Cos(2 * MathF.PI * i / (Size - 1))).ToArray();
    private readonly Complex[] spectrum = new Complex[Size];

    // Approximate first and second formant centers in Hz, used only for animation.
    private static readonly (Preset Key, int First, int Second)[] Templates =
    {
        (Preset.Aa, 780, 1300), (Preset.Ih, 310, 2400), (Preset.Ou, 320, 870),
        (Preset.Ee, 530, 1950), (Preset.Oh, 540, 1030)
    };

    public VoiceFrame Analyze(ReadOnlySpan<float> samples, int rate, float level)
    {
        if (rate < 8000 || rate > 192000 || samples.Length != Size || !float.IsFinite(level) || level <= 0)
            return default;
        // Window and bit-reverse the mono frame before the radix-2 FFT.
        for (int i = 0, j = 0; i < Size; i++)
        {
            if (!float.IsFinite(samples[i])) return default;
            spectrum[j] = samples[i] * Window[i];
            int bit = Size >> 1;
            while ((j & bit) != 0) { j ^= bit; bit >>= 1; }
            j |= bit;
        }
        for (int width = 2; width <= Size; width *= 2)
            for (int start = 0; start < Size; start += width)
                for (int i = 0; i < width / 2; i++)
                {
                    int a = start + i, b = a + width / 2;
                    var t = spectrum[b] * Roots[i * (Size / width)];
                    spectrum[b] = spectrum[a] - t;
                    spectrum[a] += t;
                }

        // Pool harmonics into 100 Hz bands. Compare the two resonances together
        // so a strong fundamental alone doesn't control the mouth shape.
        Span<double> bands = stackalloc double[33];
        bands.Clear();
        double total = 0;
        for (int i = 1; i < Size / 2; i++)
        {
            double hz = (double)i * rate / Size;
            if (hz < 170) continue;
            int band = (int)Math.Round(hz / 100);
            if (band >= bands.Length) break;
            var bin = spectrum[i];
            double power = bin.Real * bin.Real + bin.Imaginary * bin.Imaginary;
            bands[band] += power;
            total += power;
        }
        if (total < 1e-5) return default;
        double best = 0;
        Preset winner = default;
        foreach (var (key, first, second) in Templates)
        {
            double low = 0, high = 0;
            for (int i = 2; i < bands.Length; i++)
            {
                double x = (100 * i - first) / 145.0;
                double y = (100 * i - second) / (second * .13);
                low += bands[i] * Math.Exp(-.5 * x * x);
                high += bands[i] * Math.Exp(-.5 * y * y);
            }
            double score = Math.Sqrt(low * high) / total;
            if (score <= best) continue;
            best = score;
            winner = key;
        }
        return best > .1 ? new VoiceFrame(winner, level) : default;
    }
}
