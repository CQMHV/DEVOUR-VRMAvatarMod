// SPDX-License-Identifier: AGPL-3.0-only
using Devour;
using Devour.VRMAvatarMod.Rendering;
using Devour.VRMAvatarMod;
using UnityEngine;

namespace UnityEngine
{
    internal readonly record struct Vector3(float X, float Y, float Z)
    {
        public float x => X;
        public float y => Y;
        public float z => Z;
        public float magnitude => MathF.Sqrt(X * X + Y * Y + Z * Z);
        public static Vector3 operator /(Vector3 a, float b) => a * (1f / b);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.X * b, a.Y * b, a.Z * b);
    }

    internal sealed class Light : Behaviour
    {
        public Transform transform = new();
        public float range = 2, intensity = 1;
        public int cullingMask = -1;
    }
}

internal static class EmoteFillTests
{
    public static void Run(Action<bool, string> check)
    {
        var fill = new EmoteFill();
        var origin = new Vector3(3, 1.6f, 4);
        var direction = new Vector3(0, 0, -1);
        var camera = new Transform { position = origin + direction * 3.1f };
        var initial = new Vector3(.1f, -.15f, .05f);
        var light = new Light { cullingMask = 123, intensity = .8f };
        light.transform.parent = camera;
        light.transform.localPosition = initial;
        light.gameObject.SetActive(false);
        bool Restored() => light.transform.localPosition == initial && light.intensity == .8f &&
            light.cullingMask == 123 && !light.gameObject.activeSelf && light.enabled;
        void Begin(float length, int layer = 9) => fill.Begin(light, camera, layer, origin, direction, length);
        Begin(3.1f);
        check(light.isActiveAndEnabled && light.cullingMask == (1 << 9), "third person lights only the avatar layer");
        check(Math.Abs(light.transform.position.Z - 2.8f) < .0001f && light.intensity == .8f,
            "standard shoulder view keeps the native light within range");
        Begin(.6f);
        check(light.intensity == .8f, "nested render cannot replace the saved state");
        fill.Restore();
        check(Restored(), "post render restores light position, intensity, mask and activation");
        fill.Restore();
        check(Restored(), "restoration is idempotent");
        camera.position = origin + direction * .6f;
        Begin(.6f);
        check(light.transform.position == camera.position && Math.Abs(light.intensity - .2f) < .0001f,
            "close wall clamps the light to the camera and reduces intensity");
        fill.Restore();
        Begin(.54f);
        check(Restored(), "blocked view stays unlit");
        Begin(3, -1);
        check(Restored(), "hidden avatar stays unlit");
        fill.Begin(light, new Transform(), 9, origin, direction, 3);
        check(Restored(), "another camera cannot borrow the emote light");
        fill.Begin(null, camera, 9, origin, direction, 3);
        check(Restored(), "missing light does not break third person");

        light.gameObject.SetActive(true);
        foreach (bool thirdPerson in new[] { true, false })
        {
            var mode = LocalView.Select(false, true, true, thirdPerson, true);
            check(mode.Show && mode.OffsetCamera == thirdPerson, "emote respects F5 without changing native light");
            Begin(3);
            fill.Restore();
            check(light.isActiveAndEnabled && light.transform.localPosition == initial &&
                light.intensity == .8f && light.cullingMask == 123, "native emote light stays untouched");
        }
        light.enabled = false;
        Begin(3);
        check(light.isActiveAndEnabled, "inactive component can illuminate third person after an emote");
        fill.Restore();
        check(light.gameObject.activeSelf && !light.enabled && light.transform.localPosition == initial,
            "restore component without disabling the object");
        Begin(3);
        light.Destroyed = true;
        fill.Restore();
        var next = new Light();
        next.transform.parent = camera;
        next.gameObject.SetActive(false);
        fill.Begin(next, camera, 8, origin, direction, 3);
        check(next.isActiveAndEnabled, "a destroyed light does not block the next scene");
        fill.Restore();
        CheckCamera(check);
    }

    private static void CheckCamera(Action<bool, string> check)
    {
        var main = new Camera();
        var other = new Camera();
        var lamp = new Light();
        lamp.transform.parent = main.transform;
        lamp.gameObject.SetActive(false);
        var scene = new Survival { m_EmoteLight = lamp };
        UnityEngine.Object.World.Add(scene);
        var owner = new Transform();
        var rig = new Animator { Visible = true };
        using var view = new AvatarView(rig, [], null);
        bool staged = false;
        ViewContext? Classify(Camera camera, bool switched)
        {
            if (switched && (!staged || camera != other)) return null;
            return ViewContext.Resolve(camera, scene, null);
        }
        using (var thirdPerson = new ThirdPerson(Classify))
        {
            thirdPerson.Prepare(main, owner, view);
            Camera.onPreCull.Invoke(other);
            check(!lamp.isActiveAndEnabled, "unrelated camera does not activate fill");
            Camera.onPreCull.Invoke(main);
            check(lamp.isActiveAndEnabled && main.transform.position.magnitude > 3 &&
                Math.Abs(lamp.transform.position.magnitude - 1.2f) < .001f, "third person offsets the camera and lights the avatar");
            Camera.onPostRender.Invoke(other);
            check(lamp.isActiveAndEnabled, "unrelated camera does not end the third person pass");
            Camera.onPostRender.Invoke(main);
            check(!lamp.isActiveAndEnabled && main.transform.position == default, "third person post render resets both transforms");
            check(ThirdPerson.Zoom(3.05f, 1) == 2.8f && ThirdPerson.Zoom(3.05f, -1) == 3.3f &&
                ThirdPerson.Zoom(3.05f, 0) == 3.05f, "wheel direction, step and no input");
            check(ThirdPerson.Zoom(.85f, 1) == .8f && ThirdPerson.Zoom(5.95f, -1) == 6,
                "zoom respects slider bounds");
            check(ThirdPerson.Zoom(3.05f, 2) == 2.55f && ThirdPerson.Zoom(3.05f, -.1f) == 3.3f,
                "multiple wheel notches and fractional input");
            foreach (float distance in new[] { .8f, 3.05f, 6f })
            {
                Plugin.CameraDistance.Value = distance;
                Camera.onPreCull.Invoke(main);
                var expected = new Vector3(.64f, -.23f, -3.05f) * (distance / 3.05f);
                check((main.transform.position - expected).magnitude < .0001f, "preserve shoulder framing");
                Camera.onPostRender.Invoke(main);
                check(main.transform.position == default, "zoom does not move gameplay aim");
            }
            Behaviour[] enemies = [new AzazelZaraBehaviour(), new SurvivalAzazelBehaviour(), new SurvivalDemonBehaviour(),
                new GhostBehaviour(), new PurgatoryGhostBehaviour(), new PurgatoryCorpseBehaviour(), new SpiderBehaviour(),
                new BoarBehaviour(), new CorpseBehaviour(), new CrowBehaviour(), new MonkeyBehaviour()];
            Physics.Actors = enemies.Select(actor => new RaycastHit(new Collider { ParentActor = actor }, .25f)).ToArray();
            Camera.onPreCull.Invoke(main);
            check(Math.Abs(main.transform.position.z + 6) < .001f, "monster colliders cannot push the camera in");
            Camera.onPostRender.Invoke(main);
            Physics.Actors = Enumerable.Repeat(Physics.Actors, 5).SelectMany(group => group).ToArray();
            Physics.Wall = 1.5f;
            Camera.onPreCull.Invoke(main);
            check(Math.Abs(main.transform.position.magnitude - 1.44f) < .001f && Plugin.CameraDistance.Value == 6,
                "find a wall beyond two full buffers of monster colliders without changing preference");
            Camera.onPostRender.Invoke(main);
            Physics.Actors = [];
            Physics.Wall = 0;
            Camera.onPreCull.Invoke(main);
            check(Math.Abs(main.transform.position.z + 6) < .001f, "camera recovers distance after obstacle");
            Camera.onPostRender.Invoke(main);
            Plugin.CameraDistance.Value = ThirdPerson.DefaultDistance;
            Plugin.NightFill.Value = 0;
            Camera.onPreCull.Invoke(main);
            check(!lamp.isActiveAndEnabled && main.transform.position != default, "scene-only lighting still offsets third person");
            Camera.onPostRender.Invoke(main);
            Plugin.NightFill.Value = .08f;
            Camera.onPreCull.Invoke(main);
            thirdPerson.Prepare(null, owner, view);
            check(!lamp.isActiveAndEnabled && main.transform.position == default, "missed post render cleans up on prepare");
            lamp.gameObject.SetActive(true);
            Camera.onPreCull.Invoke(main);
            Camera.onPostRender.Invoke(main);
            check(lamp.isActiveAndEnabled && main.transform.position == default, "native emote retains control");
            thirdPerson.Prepare(main, owner, view);
            Camera.onPreCull.Invoke(main);
            check(lamp.isActiveAndEnabled && main.transform.position == default, "active emote light prevents a late offset");
            var pivot = new Transform { position = new Vector3(10, 3, 0) };
            var cut = Quaternion.Euler(30, 150, 17);
            other.transform.rotation = cut;
            thirdPerson.Prepare(other, owner, view, true, pivot, 36, 0);
            Camera.onPreCull.Invoke(other);
            check(other.transform.rotation == Quaternion.Euler(0,90,0) && other.transform.position.x < 7.1f &&
                lamp.isActiveAndEnabled, "orbit follows carried pivot even with native emote light");
            Camera.onPostRender.Invoke(other);
            check(other.transform.rotation == cut && other.transform.position == default, "restore native shot pose");
            Physics.Actors = [new(new Collider(), 0), new(new Collider { ParentActor = new KnockoutRagdoll() }, .1f),
                new(new Collider { ParentActor = new JumpScare() }, .2f)];
            thirdPerson.Prepare(other, owner, view, true, pivot);
            Camera.onPreCull.Invoke(other);
            check((other.transform.position-pivot.position).magnitude > 3 && rig.Visible,
                "initial overlap and execution actors do not collapse the orbit");
            Camera.onPostRender.Invoke(other);
            Physics.Actors = [new(new Collider { Surface = 1.15f }, 0)];
            Camera.onPreCull.Invoke(other);
            check(Math.Abs((other.transform.position-pivot.position).magnitude - 1.09f) < .001f,
                "a wall crossing the center ray still blocks an initially overlapping sphere");
            Camera.onPostRender.Invoke(other);
            Physics.Actors = [new(new Collider(), 0)];
            Physics.Wall = 1.5f;
            thirdPerson.Prepare(other, owner, view, true, pivot, 0, 100);
            Camera.onPreCull.Invoke(other);
            check(other.transform.rotation == Quaternion.Euler(-80,90,0) &&
                Math.Abs((other.transform.position - pivot.position).magnitude - 1.44f) < .001f,
                "orbit retains yaw, clamps pitch and respects walls");
            Physics.Actors = [];
            Physics.Wall = .1f;
            thirdPerson.Prepare(other, owner, view, true, pivot, 2, 0);
            Camera.onPreCull.Invoke(other);
            check(other.transform.rotation == Quaternion.Euler(-80,95,0) &&
                (other.transform.position - pivot.position).magnitude < .1f, "wall never locks orbit");
            Camera.onPostRender.Invoke(other);
            rig.Visible = true;
            Physics.Wall = 0;
            staged = true;
            other.gameObject.Component = new JumpScare();
            var savedDistance = Plugin.CameraDistance.Value;
            thirdPerson.Prepare(main, owner, view, true, pivot);
            Camera.onPreCull.Invoke(other);
            check(other.transform.position == default && other.transform.rotation == cut,
                "late jump scare keeps the authored close-up");
            Camera.onPostRender.Invoke(other);
            thirdPerson.Prepare(other, owner, view, true, pivot, 12, 4);
            Camera.onPreCull.Invoke(other);
            check(other.transform.position == default && other.transform.rotation == cut &&
                Plugin.CameraDistance.Value == savedDistance, "direct scare camera ignores orbit without changing zoom");
            Camera.onPostRender.Invoke(other);
            scene.Scare = true;
            other.gameObject.Component = new KnockoutRagdoll();
            thirdPerson.Prepare(main, owner, view, true, pivot);
            Camera.onPreCull.Invoke(other);
            check(other.transform.position.magnitude > 3 && other.transform.position.magnitude < 4,
                "carry camera resumes immediately even with a lingering scare flag");
            scene.Scare = false;
            Camera.onPostRender.Invoke(other);
            thirdPerson.Prepare(null, owner, view, true);
            Camera.onPreCull.Invoke(main);
            check(main.transform.position == default, "unknown camera during handoff is untouched");
            Camera.onPreCull.Invoke(other);
            check(other.transform.position.magnitude > 3, "dedicated shot without a tagged camera");
            thirdPerson.Prepare(main, owner, view);
            check(other.transform.rotation == cut && other.transform.position == default, "recover interrupted orbit");
            other.gameObject.Component = null;
            scene.m_Azazel = new() { Component = new AzazelNathanBehaviour { dropPlayerCamera = other.gameObject } };
            thirdPerson.Prepare(main, owner, view, true, pivot, 8, 0);
            Camera.onPreCull.Invoke(other);
            check(other.transform.rotation != cut && other.transform.position.magnitude > 3 &&
                other.transform.position.magnitude < 4, "F5 after scare orbits the detached drop camera");
            Camera.onPostRender.Invoke(other);
            check(other.transform.rotation == cut && other.transform.position == default, "restore drop camera");
            scene.m_Azazel = null;
            other.gameObject.Component = new JumpScare();
            thirdPerson.Prepare(main, owner, view);
            scene.m_endingCamera = main;
            lamp.gameObject.SetActive(false);
            Camera.onPreCull.Invoke(main);
            check(main.transform.position == default && !lamp.isActiveAndEnabled, "ending takes over between prepare and render");
            scene.m_endingCamera = null;
            Camera.onPreCull.Invoke(other);
            check(other.transform.rotation == cut && other.transform.position == default && !lamp.isActiveAndEnabled,
                "late scare keeps native pose and lighting after preparing normal play");
            Camera.onPostRender.Invoke(other);
            lamp.gameObject.SetActive(false);
            Camera.onPreCull.Invoke(main);
            check(lamp.isActiveAndEnabled, "third person resumes after the close-up");
            Camera.onPostRender.Invoke(main);
            SessionHelpers.instance.vrMode = true;
            Camera.onPreCull.Invoke(main);
            check(main.transform.position == default && !lamp.isActiveAndEnabled, "VR transition after prepare blocks mono rendering");
            other.gameObject.Component = new KnockoutRagdoll();
            Camera.onPreCull.Invoke(other);
            check(other.transform.position == default && other.transform.rotation == cut, "VR skips staged mono cameras");
            SessionHelpers.instance.vrMode = false;
            Camera.onPreCull.Invoke(main);
            check(main.transform.position != default, "desktop rendering resumes");
        }
        check(!lamp.isActiveAndEnabled && main.transform.position == default, "third person disposal during render restores state");
        UnityEngine.Object.World.Remove(scene);
    }
}
