// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.UI;

// Never invoke a complete UnityEvent. A receiver can also address the match,
// audio manager and end-of-round HUD. Read the authored cue for a local action.
internal sealed class EndingSignals
{
    private readonly Dictionary<string, float> cues = new();
    internal float this[string method] => cues[method];

    internal EndingSignals(GameObject root, PlayableDirector director)
    {
        var asset = director.playableAsset.Cast<TimelineAsset>();
        var receivers = root.GetComponentsInChildren<SignalReceiver>(true);
        for (int i = 0; i < asset.outputTrackCount; i++)
        {
            var track = asset.GetOutputTrack(i);
            if (!track.TryCast<SignalTrack>()) continue;
            for (int j = 0; j < track.GetMarkerCount(); j++)
            {
                var marker = track.GetMarker(j).TryCast<SignalEmitter>();
                if (!marker || !marker.asset) continue;
                foreach (var receiver in receivers)
                {
                    var reaction = receiver.GetReaction(marker.asset);
                    if (reaction == null) continue;
                    for (int k = 0; k < reaction.GetPersistentEventCount(); k++)
                    {
                        var target = reaction.GetPersistentTarget(k)?.TryCast<Component>();
                        if (target && target.transform.IsChildOf(root.transform))
                            cues.TryAdd(reaction.GetPersistentMethodName(k), (float)marker.time);
                    }
                }
            }
        }
    }
}

// The simulation always stays at its furthest frame. Scrubbing only changes
// which snapshot is copied to the director's visible skeleton.
internal sealed class EndingWorld : IDisposable
{
    private readonly Scene scene;
    private readonly GameObject root;
    private readonly PhysicsScene physics;
    private readonly List<(Rigidbody Body, Transform Bone)> pairs = new();
    private readonly EndingFrames<(Vector3 P, Quaternion Q)[]> frames = new();
    private (Vector3 P, Quaternion Q)[] sample;
    private Action<float> advance;
    private float start;
    private bool built;

    internal EndingWorld()
    {
        scene = SceneManager.CreateScene("VRM cinema " + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters { localPhysicsMode = LocalPhysicsMode.Physics3D });
        physics = PhysicsSceneExtensions.GetPhysicsScene(scene);
        root = new GameObject("CG simulation");
        root.SetActive(false);
        SceneManager.MoveGameObjectToScene(root, scene);
    }

    internal void Ghosts(GameObject set)
    {
        var actors = new List<SimpleMoveTowards>();
        foreach (var source in set.GetComponentsInChildren<SimpleMoveTowards>(true))
        {
            var copy = Object.Instantiate(source.gameObject, root.transform, true);
            var ghost = copy.GetComponent<SimpleMoveTowards>();
            foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (script && script != ghost) Object.DestroyImmediate(script);
            foreach (var part in copy.GetComponentsInChildren<Renderer>(true)) part.enabled = false;
            foreach (var component in copy.GetComponentsInChildren<Behaviour>(true)) component.enabled = false;
            foreach (var audio in copy.GetComponentsInChildren<AudioSource>(true)) audio.playOnAwake = false;
            ghost.hasArrivedMethod = null;
            copy.SetActive(true);
            actors.Add(ghost);
            pairs.Add((copy.GetComponent<Rigidbody>(), source.transform));
        }
        advance = _ =>
        {
            foreach (var ghost in actors)
                if (!ghost.hasArrived) ghost.FixedUpdate();
        };
    }

    // Only geometry is copied, never a live map object or its scripts.
    private void Scenery(Scene map, Vector3 center)
    {
        foreach (var item in map.GetRootGameObjects())
        foreach (var source in item.GetComponentsInChildren<Collider>())
        {
            if (!source.enabled || source.isTrigger || source.attachedRigidbody ||
                source.bounds.SqrDistance(center) > 100) continue;
            var copy = new GameObject(source.name);
            copy.transform.SetParent(root.transform, false);
            copy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            copy.transform.localScale = source.transform.lossyScale;
            copy.layer = source.gameObject.layer;
            if (source.TryCast<BoxCollider>() is { } box)
            {
                var c = copy.AddComponent<BoxCollider>();
                c.center = box.center;
                c.size = box.size;
            }
            else if (source.TryCast<MeshCollider>() is { } mesh && mesh.sharedMesh)
                copy.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
            else if (source.TryCast<TerrainCollider>() is { } terrain)
                copy.AddComponent<TerrainCollider>().terrainData = terrain.terrainData;
        }
    }

    internal void Ragdolls(GameObject prefab, IReadOnlyList<Animator> players, Scene map, float release)
    {
        start = release;
        Scenery(map, players[0].transform.position);
        foreach (var player in players)
        {
            var copy = Object.Instantiate(prefab, root.transform, false);
            foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (script) Object.DestroyImmediate(script);
            foreach (var behaviour in copy.GetComponentsInChildren<Behaviour>(true))
                if (behaviour) behaviour.enabled = false;
            foreach (var part in copy.GetComponentsInChildren<Renderer>(true)) part.enabled = false;
            foreach (var audio in copy.GetComponentsInChildren<AudioSource>(true)) audio.playOnAwake = false;
            copy.transform.localScale = player.transform.lossyScale;
            copy.transform.SetPositionAndRotation(player.transform.position, player.transform.rotation);
            var joints = copy.GetComponentsInChildren<CharacterJoint>(true);
            var chain = new HashSet<int>();
            foreach (var joint in joints)
            {
                chain.Add(joint.transform.GetInstanceID());
                if (joint.connectedBody) chain.Add(joint.connectedBody.transform.GetInstanceID());
            }
            if (chain.Count == 0) throw new InvalidDataException("Missing ending ragdoll joints");
            int layer = LayerMask.NameToLayer("Ragdoll");
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (var body in copy.GetComponentsInChildren<Rigidbody>(true))
                if (!chain.Contains(body.transform.GetInstanceID()))
                {
                    body.isKinematic = true;
                    body.detectCollisions = false;
                }
            void Pair(Transform physical, Transform animated)
            {
                if (chain.Contains(physical.GetInstanceID()) && physical.GetComponent<Rigidbody>() is { } body)
                {
                    physical.gameObject.layer = layer;
                    body.constraints = RigidbodyConstraints.None;
                    body.detectCollisions = true;
                    body.isKinematic = false;
                    body.useGravity = true;
                    foreach (var c in physical.GetComponents<Collider>())
                    {
                        c.enabled = true;
                        c.isTrigger = false;
                    }
                    pairs.Add((body, animated));
                }
                for (int i = 0; i < physical.childCount; i++)
                {
                    var child = physical.GetChild(i);
                    var bone = animated.Find(child.name);
                    if (!bone) continue;
                    child.localPosition = bone.localPosition;
                    child.localRotation = bone.localRotation;
                    Pair(child, bone);
                }
            }
            Pair(copy.transform, player.transform);
            copy.SetActive(true);
        }
    }

    internal void Ropes(CarnivalBalloonEndingController show, int seats, float cut, PlayableDirector director)
    {
        var copy = Object.Instantiate(show.gameObject, root.transform, true);
        var rig = copy.GetComponent<CarnivalBalloonEndingController>();
        var poles = rig.PoleRopeAnchors.ToArray();
        var anchors = rig.PlayerRopeAnchors.ToArray();
        var starts = rig.PlayerRopeStartRigidbodies.ToArray();
        var ends = rig.PlayerRopeEndRigidbodies.ToArray();
        var visible = show.gameObject.GetComponentsInChildren<Rigidbody>(true);
        var bodies = copy.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            pairs.Add((bodies[i], visible[i].transform));
            visible[i].isKinematic = true;
            visible[i].detectCollisions = false;
        }
        foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true))
            if (script && !script.TryCast<RigidbodyJoin>()) Object.DestroyImmediate(script);
        foreach (var component in copy.GetComponentsInChildren<Behaviour>(true))
            if (component) component.enabled = false;
        foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        foreach (var audio in copy.GetComponentsInChildren<AudioSource>(true)) audio.playOnAwake = false;
        var targets = show.PlayerRopeAnchors.ToArray();
        for (int i = 0; i < seats; i++)
        {
            anchors[i].GetComponent<FixedJoint>().connectedBody = starts[i];
            poles[i].connectedBody = ends[i];
        }
        copy.SetActive(true);
        bool released = false;
        advance = t =>
        {
            director.time = t;
            director.Evaluate();
            for (int i = 0; i < seats; i++)
            {
                var rb = anchors[i].GetComponent<Rigidbody>();
                rb.position = targets[i].position;
                rb.rotation = targets[i].rotation;
                if (!released && t >= cut) Object.DestroyImmediate(poles[i]);
            }
            released |= t >= cut;
        };
    }

    internal void Sample(float time)
    {
        sample = null;
        if (pairs.Count == 0 || time < start) return;
        if (!built)
        {
            root.SetActive(true);
            // Unused outfits and seats have dormant bodies at the origin.
            // Their positions must never overwrite animated bone transforms.
            pairs.RemoveAll(pair => !pair.Body.gameObject.activeInHierarchy);
            if (pairs.Count == 0) throw new InvalidDataException("Empty ending physics rig");
            foreach (var join in root.GetComponentsInChildren<RigidbodyJoin>()) join.Start();
            built = true;
        }
        sample = frames.At(time - start, Capture);
    }

    private (Vector3, Quaternion)[] Capture(int index)
    {
        if (index > 0)
        {
            advance?.Invoke(start + index * Interaction.Step);
            physics.Simulate(Interaction.Step);
        }
        var pose = new (Vector3, Quaternion)[pairs.Count];
        for (int i = 0; i < pairs.Count; i++)
            pose[i] = (pairs[i].Body.position, pairs[i].Body.rotation);
        return pose;
    }

    internal void Restore()
    {
        if (sample == null) return;
        for (int i = 0; i < pairs.Count; i++)
            pairs[i].Bone.SetPositionAndRotation(sample[i].P, sample[i].Q);
    }

    public void Dispose()
    {
        if (root) root.SetActive(false);
        if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
    }
}
