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
