// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.UI;

// The preview renders at a capped rate but can redraw faster during mouse input.
// Measure actual unscaled time between renders, not between game frames.
internal struct PreviewClock
{
    private float? last;

    public (float Seconds, bool Reset) Step(float now)
    {
        float elapsed = now - (last ?? now);
        bool reset = !last.HasValue || elapsed < 0 || elapsed > .15f;
        last = now;
        return (reset ? 1f / 30 : Math.Min(elapsed, .05f), reset);
    }
}

internal struct CinemaCadence
{
    private float next;
    private bool drawn;
    internal bool Due(float now, bool running, bool changed)
    {
        if (drawn && !changed && (!running || now < next)) return false;
        const float step = 1f / 30;
        next = drawn && !changed && now - next < step ? next + step : now + step;
        drawn = true;
        return true;
    }
}

// Unscaled time keeps the transport usable while the game is paused.
internal sealed class PreviewPlayback
{
    public float Duration { get; private set; }
    public float Position { get; private set; }
    public bool Running { get; private set; }
    public bool Loop { get; set; }
    private float last;
    private bool reset;
    internal bool PendingSeek => reset;

    public void Start(PreviewScene scene, float duration, float now)
    {
        if (!float.IsFinite(duration) || duration <= 0) throw new ArgumentOutOfRangeException(nameof(duration));
        Duration = duration;
        Loop = scene is PreviewScene.Idle or PreviewScene.Carry or PreviewScene.Crawl;
        Restart(now);
    }

    private void Restart(float now)
    {
        Position = 0;
        Running = reset = true;
        last = now;
    }

    public void ResumeAfterLoad(float now)
    {
        last = now;
        reset = true;
    }

    public void Toggle(float now)
    {
        if (Duration == 0) return;
        if (!Running && Position >= Duration) Restart(now);
        else
        {
            Running = !Running;
            last = now;
        }
    }

    public void Seek(float fraction)
    {
        if (!float.IsFinite(fraction) || Duration == 0) return;
        Position = Math.Clamp(fraction, 0, 1) * Duration;
        Running = false;
        reset = true;
    }

    public bool Advance(float now)
    {
        if (Running)
        {
            Position += Math.Max(0, now - last);
            if (Position >= Duration)
            {
                if (Loop)
                {
                    Position %= Duration;
                    reset = true;
                }
                else
                {
                    Position = Duration;
                    Running = false;
                }
            }
        }
        last = now;
        bool discontinuity = reset;
        reset = false;
        return discontinuity;
    }
}
