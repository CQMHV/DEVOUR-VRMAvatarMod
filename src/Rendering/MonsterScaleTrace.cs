// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

internal sealed class MonsterScaleTrace(Animator rig, Transform pose, Transform hip,
    Transform model, Transform modelHip, SkinnedMeshRenderer[] parts, string id, float height, float humanScale)
{
    private ScaleSample last;
    private float next;
    private bool settled, failed;

    public void Sample(bool binding)
    {
        if (failed) return;
        try
        {
            float time = Time.unscaledTime;
            if (!binding && time < next) return;
            next = time + (binding ? 1f : .5f);
            var sample = new ScaleSample(pose.localScale, pose.lossyScale, hip.lossyScale, model.lossyScale);
            if (settled && !sample.ChangedFrom(last)) return;
            string stage = binding ? "bind" : settled ? "change" : "shown";
            settled = !binding;
            last = sample;
            string path = pose.name;
            for (var parent = pose.parent; parent; parent = parent.parent)
                path = parent.name + "/" + path;
            string bounds = binding ? "" : $" sourceBoundsY={SpanY(parts)} vrmBoundsY={SpanY(model.GetComponentsInChildren<Renderer>(true))}";
            Plugin.Logger.LogInfo(FormattableString.Invariant(
                $"[MonsterScale] {stage} t={time:F2} scene={rig.gameObject.scene.name} rig={rig.GetInstanceID()} root={pose.GetInstanceID()} view={model.GetInstanceID()} path={path} avatar={rig.avatar.name} model={id} pos={Vec(pose.position)} humanScale={humanScale:F5} vrmTop={height:F4} poseLocal={Vec(sample.Local)} poseWorld={Vec(sample.World)} hipWorld={Vec(sample.Hip)} vrmLocal={Vec(model.localScale)} vrmWorld={Vec(sample.Model)} scaledTop={height * Math.Abs(sample.Model.y):F4} hipY={hip.position.y:F3} vrmHipY={modelHip.position.y:F3}{bounds}"));
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Logger.LogWarning($"[MonsterScale] rig={rig.GetInstanceID()} sampling failed: {e}");
        }
    }

    private static string Vec(Vector3 v) => FormattableString.Invariant($"({v.x:F5},{v.y:F5},{v.z:F5})");

    // World bounds vary with animation and culling. Never use them to drive scale.
    private static string SpanY(IEnumerable<Renderer> renderers)
    {
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        foreach (var r in renderers)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            var bounds = r.bounds;
            min = Math.Min(min, bounds.min.y);
            max = Math.Max(max, bounds.max.y);
        }
        return min <= max ? FormattableString.Invariant($"{max - min:F4}") : "n/a";
    }
}
