// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Callback = UnityEngine.Camera.CameraCallback;
using Delegate = Il2CppSystem.Delegate;

namespace Devour.VRMAvatarMod.Rendering;

// Built-in pipeline. Keep the game's aim and locomotion camera untouched outside rendering.
internal sealed class ThirdPerson : IDisposable
{
    private readonly Callback begin, end;
    private readonly Il2CppStructArray<RaycastHit> hits = new(24);
    private Camera target, rendering;
    private Transform owner;
    private AvatarView view;
    private Vector3 saved;
    private bool reported;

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
    }

    private void Before(Camera camera)
    {
        if (!target || camera != target || !owner || rendering || view == null) return;
        try
        {
            var t = camera.transform;
            var direction = t.rotation * new Vector3(.64f, -.23f, -3.05f);
            float length = direction.magnitude;
            direction /= length;
            // Include scenery, ignore trigger volumes and the player itself.
            int count = Physics.SphereCastNonAlloc(t.position, .22f, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) length = 0;
            for (int i = 0; i < count; ++i)
            {
                var hit = hits[i];
                var collider = hit.collider;
                if (!collider || collider.transform.IsChildOf(owner)) continue;
                length = Mathf.Min(length, hit.distance - .06f);
            }
            if (length < .55f)
            {
                view.Hide();
                return;
            }
            saved = t.position;
            rendering = camera;
            t.position = saved + direction * length;
            if (!reported)
            {
                Plugin.Logger.LogInfo($"Third-person camera active, distance={length:F2}, mask={camera.cullingMask:X}.");
                reported = true;
            }
        }
        catch (Exception error)
        {
            Restore();
            target = null;
            Plugin.Logger.LogError(error);
        }
    }

    private void After(Camera camera)
    {
        if (rendering && camera == rendering) Restore();
    }

    private void Restore()
    {
        if (rendering) rendering.transform.position = saved;
        rendering = null;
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
