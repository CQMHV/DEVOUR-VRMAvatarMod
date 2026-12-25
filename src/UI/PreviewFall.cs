// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.UI;

// A private physics world for the original Cultist rigidbodies and joints.
// Its coordinates are relative to the player's root at release. Cache the
// fixed-step poses so reverse seeks and loops never reapply an impulse.
internal sealed class PreviewFall : IDisposable
{
    private readonly Scene scene;
    private PhysicsScene physics;
    private GameObject container;
    private Rigidbody[] bodies;
    private Transform[] bones;
    private readonly List<(Vector3 Position, Quaternion Rotation)[]> frames = new();
    private Vector3 second;
    private bool hit;
    internal Vector3 Origin { get; private set; }
    internal Quaternion Facing { get; private set; }

    internal PreviewFall(GameObject prefab, Transform source, Vector3 origin, Quaternion facing,
        bool bat, Vector3 firstImpact, Vector3 secondImpact)
    {
        Origin = origin;
        Facing = facing;
        scene = SceneManager.CreateScene("VRM preview " + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters { localPhysicsMode = LocalPhysicsMode.Physics3D });
        try
        {
            physics = PhysicsSceneExtensions.GetPhysicsScene(scene);
            container = new GameObject("Preview physics");
            container.SetActive(false);
            SceneManager.MoveGameObjectToScene(container, scene);
            var clone = Object.Instantiate(prefab, container.transform, false);
            foreach (var script in clone.GetComponentsInChildren<MonoBehaviour>(true))
                if (script) Object.DestroyImmediate(script);
            foreach (var component in clone.GetComponentsInChildren<Behaviour>(true))
                if (component) component.enabled = false;
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.SetActive(true);
            var floor = new GameObject("Floor");
            SceneManager.MoveGameObjectToScene(floor, scene);
            floor.transform.SetParent(container.transform, false);
            floor.transform.localPosition = Vector3.down * (origin.y + .5f);
            floor.AddComponent<BoxCollider>().size = new Vector3(100, 1, 100);

            var pairs = new List<(Rigidbody Body, Transform Bone)>();
            void Copy(Transform physical, Transform animated)
            {
                if (physical.GetComponent<Rigidbody>() is { } rb) pairs.Add((rb, animated));
                for (int i = 0; i < physical.childCount; i++)
                {
                    var child = physical.GetChild(i);
                    var bone = animated.GetChild(i);
                    if (child.name != bone.name) throw new InvalidDataException("Preview physics hierarchy mismatch");
                    child.localPosition = bone.localPosition;
                    child.localRotation = bone.localRotation;
                    Copy(child, bone);
                }
            }
            Copy(clone.transform, source);
            if (pairs.Count == 0) throw new InvalidDataException("No preview rigidbodies");
            bodies = pairs.Select(p => p.Body).ToArray();
            bones = pairs.Select(p => p.Bone).ToArray();
            foreach (var collider in clone.GetComponentsInChildren<Collider>(true)) collider.enabled = true;
            container.SetActive(true);
            foreach (var body in bodies)
            {
                body.isKinematic = false;
                body.useGravity = true;
            }
            Capture();
            if (bat)
            {
                Impulse(firstImpact);
                second = secondImpact;
                hit = true;
            }
        }
        catch { Dispose(); throw; }
    }

    private void Impulse(Vector3 point)
    {
        foreach (var body in bodies) body.AddExplosionForce(10, point, 5, 0, ForceMode.Impulse);
    }

    private void Capture() => frames.Add(bodies.Select(b => (b.position, b.rotation)).ToArray());

    internal void Apply(Transform root, float elapsed)
    {
        int frame = Interaction.FallFrame(elapsed);
        while (frames.Count <= frame)
        {
            if (hit && frames.Count >= Interaction.FallFrame(Interaction.SecondHit - Interaction.FirstHit))
            {
                hit = false;
                Impulse(second);
            }
            physics.Simulate(Interaction.Step);
            Capture();
        }
        var pose = frames[frame];
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i].position = root.TransformPoint(pose[i].Position);
            bones[i].rotation = root.rotation * pose[i].Rotation;
        }
    }

    public void Dispose()
    {
        if (container) container.SetActive(false);
        if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
    }
}
