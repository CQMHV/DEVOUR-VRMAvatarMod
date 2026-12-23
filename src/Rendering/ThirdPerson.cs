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
    private Quaternion savedRotation;
    private Transform pivot;
    private readonly Func<Camera, bool, ViewContext?> classify;
    private readonly Dictionary<int, (ShotKind? Kind, bool Orbit, bool Blocked)> traces = new();
    private bool orbit, hasHeading, rotated;
    private float yaw, pitch;

    public ThirdPerson(Func<Camera, bool, ViewContext?> classify)
    {
        this.classify = classify;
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

    public void Prepare(Camera camera, Transform player, AvatarView avatar, bool free = false,
        Transform focus = null, float horizontal = 0, float vertical = 0)
    {
        Restore();
        if (owner != player || !free) hasHeading = false;
        pivot = focus;
        orbit = free;
        if (camera && (!free || !hasHeading))
        {
            var angles = camera.transform.rotation.eulerAngles;
            yaw = angles.y;
            pitch = angles.x > 180 ? angles.x - 360 : angles.x;
            hasHeading = true;
        }
        if (free)
        {
            yaw = (yaw + horizontal * 2.5f) % 360;
            pitch = Math.Clamp(pitch - vertical * 2.5f, -80f, 80f);
        }
        target = camera;
        owner = player;
        view = avatar;
        if (camera && !match) match = UnityEngine.Object.FindObjectOfType<Survival>();
    }

    private void Before(Camera camera)
    {
        if (!camera || !owner || rendering || view == null || !LocalView.ThirdPersonAvailable) return;
        try
        {
            // The director may enable a different camera after LateUpdate.
            bool switched = !target || camera != target;
            if (!target && !orbit) return;
            if (classify(camera, switched) is not { } frame || frame.Cinematic) return;
            // Only the scare camera owns the close-up. Carry and execution
            // cameras can already be rendering while the scare flag is set.
            if (frame.Staged && camera.gameObject.GetComponentInParent<JumpScare>()) return;
            bool free = orbit || frame.Orbit;
            var light = match ? match.m_EmoteLight : null;
            // The game may start its emote between LateUpdate and pre-cull.
            if (!free && light && light.isActiveAndEnabled) return;
            var t = camera.transform;
            // Scale the whole shoulder offset to keep framing stable as the camera moves.
            float distance = Plugin.CameraDistance.Value;
            var origin = free && !switched && pivot && !(frame.Staged && !orbit) ? pivot.position : t.position;
            var rotation = free ? Quaternion.Euler(pitch, yaw, 0) : t.rotation;
            var direction = rotation * new Vector3(.64f, -.23f, -DefaultDistance) * (distance / DefaultDistance);
            float length = direction.magnitude;
            direction /= length;
            // A full buffer may omit the wall behind a crowd. Repeat with more
            // space before filtering and keep the larger buffer for later frames.
            int count;
            while ((count = Physics.SphereCastNonAlloc(origin, .22f, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                hits = new(checked(hits.Length * 2));
            for (int i = 0; i < count; ++i)
            {
                var hit = hits[i];
                var collider = hit.collider;
                if (!collider || collider.transform.IsChildOf(owner) || Monster(collider)) continue;
                // Unity reports distance zero for anything already inside the
                // sphere at the pivot. Only block it if the boom crosses a face.
                float distanceToSurface = hit.distance;
                if (distanceToSurface <= 0)
                {
                    if (!collider.Raycast(new Ray(origin, direction), out var surface, length)) continue;
                    distanceToSurface = surface.distance;
                }
                length = Mathf.Min(length, Math.Max(0, distanceToSurface - .06f));
            }
            bool blocked = length < EmoteFill.MinCameraDistance;
            int id = camera.GetInstanceID();
            var trace = (frame.Kind, free, blocked);
            if (!traces.TryGetValue(id, out var previous) || trace != previous)
            {
                if (traces.Count >= 64) traces.Clear();
                traces[id] = trace;
                Plugin.Logger.LogInfo($"[F5 render] camera={camera.gameObject.name}#{id} shot={frame.Kind} orbit={free} switched={switched} blocked={blocked} length={length:F2}");
            }
            if (blocked)
            {
                view.Hide();
                if (!free) return;
                // A wall may shorten the boom but must not lock look input.
                length = Math.Max(0, length);
            }
            saved = t.position;
            savedRotation = t.rotation;
            rendering = camera;
            rotated = free;
            if (free) t.rotation = rotation;
            t.position = origin + direction * length;
            if (Plugin.NightFill.Value > 0)
                fill.Begin(light, t, view.AvatarLayer, origin, direction, length);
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
        collider.GetComponentInParent<KnockoutRagdoll>() ||
        collider.GetComponentInParent<JumpScare>() ||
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
        finally
        {
            if (camera)
            {
                camera.transform.position = saved;
                if (rotated) camera.transform.rotation = savedRotation;
            }
            rotated = false;
        }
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
