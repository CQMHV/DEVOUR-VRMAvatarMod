// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

// Borrow the gameplay camera's own emote light only for the third-person render pass.
internal sealed class EmoteFill
{
    public const float MinCameraDistance = .55f;
    private Light borrowed;
    private Vector3 localPosition;
    private float intensity;
    private int mask;
    private bool active, enabled;

    public void Begin(Light light, Transform camera, int layer, Vector3 origin, Vector3 direction, float distance)
    {
        if (borrowed || !light || light.isActiveAndEnabled || !camera || light.transform.parent != camera ||
            layer < 0 || layer > 31 || distance < MinCameraDistance || light.range <= 0) return;

        // Stay on the unobstructed camera path. At short distances reduce the
        // intensity as the light approaches the avatar instead of clipping walls.
        float desired = light.range * .6f;
        float offset = Math.Min(distance, desired);
        float ratio = offset / desired;
        localPosition = light.transform.localPosition;
        intensity = light.intensity;
        mask = light.cullingMask;
        active = light.gameObject.activeSelf;
        enabled = light.enabled;
        borrowed = light;
        light.transform.position = origin + direction * offset;
        light.cullingMask = 1 << layer;
        light.intensity = intensity * ratio * ratio;
        if (!enabled) light.enabled = true;
        if (!active) light.gameObject.SetActive(true);
    }

    public void Restore()
    {
        var light = borrowed;
        borrowed = null;
        if (!light) return;
        if (!active) light.gameObject.SetActive(false);
        if (!enabled) light.enabled = false;
        light.transform.localPosition = localPosition;
        light.intensity = intensity;
        light.cullingMask = mask;
    }
}
