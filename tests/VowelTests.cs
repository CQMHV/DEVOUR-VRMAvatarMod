// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;

internal static class VowelTests
{
    public static void Run(Action<bool, string> require)
    {
        var analyzer = new VowelSpectrum();
        var data = new float[VowelSpectrum.Size];
        require(analyzer.Analyze(data, 48000, 1) == default, "quiet spectrum");
        var vowels = new[]
        {
            (Preset.Aa, 740, 1250), (Preset.Ih, 290, 2500), (Preset.Ou, 350, 810),
            (Preset.Ee, 500, 2100), (Preset.Oh, 490, 990)
        };
        foreach (int rate in new[] { 16000, 44100, 48000 })
            foreach (int pitch in new[] { 115, 185, 230 })
                foreach (var (key, first, second) in vowels)
                {
                    // Harmonic excitation with two resonant bands, not pure formant tones.
                    Array.Clear(data);
                    for (int hz = pitch; hz < 3600; hz += pitch)
                    {
                        double amplitude = .2 * Band(hz, first, 95) + .13 * Band(hz, second, 125);
                        for (int i = 0; i < data.Length; ++i)
                            data[i] += (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / rate));
                    }
                    var actual = analyzer.Analyze(data, rate, .7f);
                    require(actual == new VoiceFrame(key, .7f), $"expected {key}, got {actual} at {pitch} Hz / {rate}");
                }
        require(analyzer.Analyze(data, 48000, 0) == default, "muted spectrum");
        require(analyzer.Analyze(data, 0, 1) == default, "no audio source");
        data[123] = float.NaN;
        require(analyzer.Analyze(data, 48000, 1) == default, "invalid PCM");
        var motion = new MouthMotion();
        motion.Animate(new(Preset.Ih, 1), .5f, true);
        motion.Animate(new(Preset.Oh, 1), .02f, false);
        require(motion.Weight(Preset.Ih) > 0 && motion.Weight(Preset.Oh) > 0 &&
            vowels.Sum(v => motion.Weight(v.Item1)) <= 1.00001f, "bounded vowel crossfade");
        motion.Animate(default, .5f, false);
        require(vowels.All(v => motion.Weight(v.Item1) == 0), "all vowels released");
        motion.Animate(new(Preset.Ou, 1), .5f, false);
        motion.Animate(default, .01f, true);
        require(motion.Weight(Preset.Ou) == 0, "clear previous speaker");
    }

    private static double Band(int hz, int center, int width) =>
        Math.Exp(-.5 * Math.Pow((double)(hz - center) / width, 2));
}
