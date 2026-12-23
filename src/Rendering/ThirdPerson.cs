// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;

namespace Devour.VRMAvatarMod.Rendering;

// Built-in pipeline. Keep the game's aim and locomotion camera untouched outside rendering.
internal sealed class ThirdPerson : IDisposable
{
    internal const float MinDistance = .8f, MaxDistance = 6, DefaultDistance = 3.05f, Step = .05f;

    internal static float Zoom(float distance, float wheel)
    {
        if (wheel == 0) return distance;
        int steps = Math.Max(1, (int)MathF.Round(MathF.Abs(wheel)));
        return Math.Clamp(MathF.Round(distance - Math.Sign(wheel) * .25f * steps, 2), MinDistance, MaxDistance);
    }

    private readonly Callback begin, end;
    private Il2CppStructArray<RaycastHit> hits = new(24);
    private readonly EmoteFill fill = new();
    private Survival match;
    private Camera target, rendering;
    private Transform owner;
    private AvatarView view;
    private Vector3 saved;

    public ThirdPerson()
    {
        begin = (Action<Camera>)Before;
        end = (Action<Camera>)After;
        Camera.onPreCull = Delegate.Combine(Camera.onPreCull, begin).Cast<Callback>();
        try { Camera.onPostRender = Delegate.Combine(Camera.onPostRender, end).Cast<Callback>(); }
        catch
        {
            Camera.onPreCull = Delegate.Remove(Camera.onPreCull, begin)?.Cast<Callback>();
            throw;
        }
    }

    public void Prepare(Camera camera, Transform player, AvatarView avatar)
    {
        Restore();
        target = camera;
        owner = player;
        view = avatar;
        if (camera && !match) match = UnityEngine.Object.FindObjectOfType<Survival>();
    }

    private void Before(Camera camera)
    {
        if (!target || camera != target || !owner || rendering || view == null) return;
        try
        {
            var light = match ? match.m_EmoteLight : null;
            // The game may start its emote between LateUpdate and pre-cull.
            if (light && light.isActiveAndEnabled) return;
            var t = camera.transform;
            // Scale the whole shoulder offset to keep framing stable as the camera moves.
            float distance = Plugin.CameraDistance.Value;
            var direction = t.rotation * new Vector3(.64f, -.23f, -DefaultDistance) * (distance / DefaultDistance);
            float length = direction.magnitude;
            direction /= length;
            // A full buffer may omit the wall behind a crowd. Repeat with more
            // space before filtering and keep the larger buffer for later frames.
            int count;
            while ((count = Physics.SphereCastNonAlloc(t.position, .22f, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                hits = new(checked(hits.Length * 2));
            for (int i = 0; i < count; ++i)
            {
                var hit = hits[i];
                var collider = hit.collider;
                if (!collider || collider.transform.IsChildOf(owner) || Monster(collider)) continue;
                length = Mathf.Min(length, hit.distance - .06f);
            }
            if (length < EmoteFill.MinCameraDistance)
            {
                view.Hide();
                return;
            }
            saved = t.position;
            rendering = camera;
            t.position = saved + direction * length;
            if (Plugin.NightFill.Value > 0)
                fill.Begin(light, t, view.AvatarLayer, saved, direction, length);
        }
        catch (Exception error)
        {
            Restore();
            target = null;
            Plugin.Logger.LogError(error);
        }
    }

    // Some enemy capsules share the Default layer with scenery.
    private static bool Monster(Collider collider) =>
        collider.GetComponentInParent<SurvivalAzazelBehaviour>() ||
        collider.GetComponentInParent<SurvivalDemonBehaviour>() ||
        collider.GetComponentInParent<GhostBehaviour>() ||
        collider.GetComponentInParent<PurgatoryGhostBehaviour>() ||
        collider.GetComponentInParent<PurgatoryCorpseBehaviour>() ||
        collider.GetComponentInParent<SpiderBehaviour>() ||
        collider.GetComponentInParent<BoarBehaviour>() ||
        collider.GetComponentInParent<CorpseBehaviour>() ||
        collider.GetComponentInParent<CrowBehaviour>() ||
        collider.GetComponentInParent<MonkeyBehaviour>();

    private void After(Camera camera)
    {
        if (rendering && camera == rendering) Restore();
    }

    private void Restore()
    {
        var camera = rendering;
        rendering = null;
        try { fill.Restore(); }
        finally { if (camera) camera.transform.position = saved; }
    }

    public void Dispose()
    {
        Restore();
        Camera.onPreCull = Delegate.Remove(Camera.onPreCull, begin)?.Cast<Callback>();
        Camera.onPostRender = Delegate.Remove(Camera.onPostRender, end)?.Cast<Callback>();
        view = null;
        target = null;
    }
}
