// SPDX-License-Identifier: AGPL-3.0-only
using Dissonance;
using Dissonance.Audio.Capture;
using Dissonance.Audio.Playback;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

internal sealed class GameVoice
{
    private DissonanceComms comms;
    private VoicePlayerState speaker;
    private float refreshAt;
    private bool local, warned;

    private VowelSpectrum analyzer;
    private Il2CppStructArray<float> samples;
    private VoiceFrame frame;
    private float nextSample;

    public VoiceFrame Read(CharacterLoader player, bool reset)
    {
        float now = Time.unscaledTime;
        try
        {
            if (reset || now >= refreshAt)
            {
                refreshAt = now + .5f;
                speaker = null;
                frame = default;
                nextSample = now;
                if (!player.entity || !player.entity.IsAttached) return default;
                if (!comms) comms = Object.FindObjectOfType<DissonanceComms>();
                if (!comms) return default;
                local = player.entity.HasControl;
                string id = local ? comms.LocalPlayerName : player.state?.DissonancePlayerId;
                if (string.IsNullOrEmpty(id) || (!local && id == comms.LocalPlayerName)) return default;
                speaker = comms.FindPlayer(id);
            }
            if (speaker == null || !comms) return default;
            bool muted = local ? comms.IsMuted : speaker.IsLocallyMuted;
            bool speaking = !muted && speaker.IsSpeaking;
            float level = MouthMotion.Level(speaking, muted, speaking ? speaker.Amplitude : 0);
            if (level == 0)
            {
                nextSample = now;
                return frame = default;
            }
            if (now < nextSample) return frame;
            nextSample = now + .02f;
            analyzer ??= new VowelSpectrum();
            samples ??= new Il2CppStructArray<float>(VowelSpectrum.Size);
            try
            {
                int rate = local ? ReadLocal() : ReadRemote();
                return frame = analyzer.Analyze(samples.AsSpan(), rate, level);
            }
            finally { samples.AsSpan().Clear(); }
        }
        catch (Exception error)
        {
            speaker = null;
            refreshAt = now + 2;
            if (!warned) Plugin.Logger.LogWarning("Voice unavailable: " + error.GetType().Name);
            warned = true;
            return default;
        }
    }

    // Read only game-owned audio on the Unity thread. The ring wraps at the
    // end of the recording clip, and _readHead points to the next unread frame.
    private int ReadLocal()
    {
        var capture = comms.MicrophoneCapture?.TryCast<BasicMicrophoneCapture>();
        if (!capture || !capture.IsRecording) return 0;
        var clip = capture._clip;
        if (!clip || clip.channels != 1 || clip.samples < VowelSpectrum.Size) return 0;
        int start = (capture._readHead + clip.samples - VowelSpectrum.Size) % clip.samples;
        return clip.GetData(samples, start) ? clip.frequency : 0;
    }

    private int ReadRemote()
    {
        var playback = speaker.Playback?.TryCast<VoicePlayback>();
        if (!playback) return 0;
        var source = playback.AudioSource;
        if (!source || !source.isPlaying || source.mute || source.volume <= 0) return 0;
        source.GetOutputData(samples, 0);
        return AudioSettings.outputSampleRate;
    }
}
