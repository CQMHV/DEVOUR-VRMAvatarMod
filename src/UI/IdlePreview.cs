// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Rendering;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Il2CppInterop.Runtime;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.UI;

// Sample only the selected motion on a private skeleton. Never instantiate
// a Bolt prefab or animate a live player. Manual time also runs in the pause menu.
internal sealed class IdlePreview : IDisposable
{
    private GameObject source;
    private Transform poseRoot;
    private CorpseRig corpseRig;
    private PoseHandle reader;
    private readonly Il2CppStructArray<float> muscles = new(HumanTrait.MuscleCount);
    private float humanScale, length;
    private PlayableGraph graph;
    private PlayableHandle motion;
    private AnimatorControllerPlayable player;
    private int flashlight = -1;
    public float Length => length;
    private Transform anchor, eventPoint, gaze, bat;
    private GenericIKLookAtTarget look;
    internal GameObject PhysicsSource { get; private set; }
    private PreviewFall fall;
    internal Transform Socket { get; private set; }
    internal Transform Root => source.transform;
    private PlayableHandle socketMotion;
    private AnimationClip socketClip;
    private float[] durations;
    private PlayableOutputHandle output;
    private PlayableHandle[] inputs;
    private AnimationClip[] clips;
    private AssetBundle bundle;
    private int current = -1;
    private const string BaseIdle = "Base Layer.Idle.Idle";
    private const string LightIdle = "Flashlight Layer.Flashlight";

    public IdleProfile Profile { get; }
    private readonly PreviewResources resources;
    internal IdlePreview(IdleProfile profile, PreviewResources resources = null)
    {
        Profile = profile;
        this.resources = resources ?? new();
    }

    internal void Park()
    {
        fall?.Dispose();
        fall = null;
        source.SetActive(false);
    }

    internal void Wake() => source.SetActive(true);

    // Each MoveNext runs on Unity's main thread. No game objects are created
    // by a worker and the caller may dispose a partly prepared source.
    internal IEnumerator<string> Prepare(StockPreview stock)
    {
        var profile = Profile;
        if (!resources.Database)
        {
            var request = Resources.LoadAsync("BoltPrefabDatabase", Il2CppType.Of<PrefabDatabase>());
            while (!request.isDone) yield return "database";
            resources.Database = request.asset?.TryCast<PrefabDatabase>();
            if (!resources.Database) throw new InvalidOperationException("Missing Bolt prefab database.");
        }
        var prefab = resources.Prefab(profile.Prefab);
        if (!prefab) throw new InvalidOperationException("Missing prefab " + profile.Prefab);
        var original = prefab.GetComponentsInChildren<Animator>(true).FirstOrDefault(a =>
            a && a.avatar && a.runtimeAnimatorController && a.runtimeAnimatorController.name == profile.Controller);
        if (!original) throw new InvalidOperationException("Missing idle controller " + profile.Controller);
        PhysicsSource = original.gameObject;
        var controller = original.runtimeAnimatorController;
        var action = profile.Sequence?.Action;
        var spider = profile.Slot == Target.Zara && profile.Sequence != null;
        var zara = spider ? prefab.GetComponent<AzazelZaraBehaviour>() : null;
        var body = profile.Slot == Target.Player ? action : null;
        string[] names = body?.BodyClips ?? [profile.Clip];
        if (profile.Track is { } track)
        {
            var directory = Application.dataPath;
            var build = resources.Archives.Read(directory, track);
            while (!build.IsCompleted) yield return "read animation track";
            bundle = AssetBundle.LoadFromMemory(build.GetAwaiter().GetResult());
            if (!bundle) throw new InvalidDataException("Cannot load clips for " + profile.Sequence.Ending.Director);
            var load = bundle.LoadAllAssetsAsync(Il2CppType.Of<AnimationClip>());
            while (!load.isDone) yield return "load animations";
            var loaded = load.allAssets.ToDictionary(c => c.name, c => c.TryCast<AnimationClip>());
            clips = track.Select(c => loaded[c.Name]).ToArray();
        }
        else
        {
            var motions = controller;
            if (spider) motions = zara.spiderAnimatorController;
            else if (profile.MotionController != null)
            {
                motions = resources.Controller(profile.MotionController);
                if (!motions) throw new InvalidOperationException("Missing controller " + profile.MotionController);
            }
            clips = resources.Clips(motions, names);
        }
        for (int i = 0; i < clips.Length; i++)
            if (!clips[i] || !float.IsFinite(clips[i].length) || clips[i].length < 0)
                throw new InvalidOperationException("Missing preview clip " + (profile.Track?[i].Name ?? names[i]));
        var clip = clips[0];
        durations = clips.Select(c => c.length).ToArray();
        length = profile.Track?.Max(c => c.End) ?? (body == null ? clip.length :
            body.Contact + durations.Skip(body.Before == null ? 0 : 1).Sum());
        if (length <= 0) throw new InvalidDataException("Missing playback duration for " + profile.Clip);
        source = new GameObject("VRM pose source");
        source.SetActive(false);
        yield return "resolve clip";
        var copies = stock == null ? null : new Dictionary<int, Transform> { [original.transform.GetInstanceID()] = source.transform };
        Transform eventSource = null;
        if (profile.Slot == Target.Sam && action != null)
            eventSource = prefab.GetComponent<AzazelSamBehaviour>().knockoutNeckBreakLookAt;
        if (profile.Slot == Target.Kai && action?.BatAttack == true)
            eventSource = prefab.GetComponent<AzazelKaiBehaviour>().KaiBaseballBatExplosion;
        var parents = new Stack<(Transform Original, Transform Copy, int Next)>();
        parents.Push((original.transform, source.transform, 0));
        var slice = Stopwatch.StartNew();
        while (parents.TryPop(out var pair))
        {
            if (pair.Next >= pair.Original.childCount) continue;
            var child = pair.Original.GetChild(pair.Next);
            parents.Push((pair.Original, pair.Copy, pair.Next + 1));
            var node = new GameObject(child.name).transform;
            if (profile.Slot != Target.Player && action != null)
            {
                if (eventSource && child == eventSource) eventPoint = node;
                if (child.name == action.Anchor) anchor = node;
                if (child.name == Interaction.Socket && pair.Copy == source.transform) Socket = node;
            }
            node.SetParent(pair.Copy, false);
            node.localPosition = child.localPosition;
            node.localRotation = child.localRotation;
            node.localScale = child.localScale;
            if (copies != null) copies.Add(child.GetInstanceID(), node);
            parents.Push((child, node, 0));
            if (slice.Elapsed.TotalMilliseconds < 2) continue;
            yield return "copy skeleton";
            slice.Restart();
        }
        yield return "copy skeleton";
        if (profile.Slot != Target.Player && action?.Anchor != null && (!anchor || !Socket))
            throw new InvalidDataException("Missing pickup anchor " + action.Anchor);
        if (eventSource && !eventPoint) throw new InvalidDataException("Missing preview event target");
        if (stock == null && profile.Slot != Target.Player && action != null)
            source.transform.localScale = original.transform.lossyScale;
        if (stock != null)
        {
            var prop = profile.Slot == Target.Kai && action?.BatAttack == true
                ? prefab.GetComponent<AzazelKaiBehaviour>().KaiBaseballBat.transform : null;
            if (prop) bat = copies[prop.GetInstanceID()];
            foreach (var step in stock.Prepare(profile.Slot, original, copies, spider, prop)) yield return step;
        }
        var animator = source.AddComponent<Animator>();
        animator.avatar = spider ? zara.spiderAvatar : original.avatar;
        if (!animator.avatar) throw new InvalidDataException("Missing preview avatar " + profile.Slot);
        animator.applyRootMotion = false;
        animator.fireEvents = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        source.SetActive(true);
        animator.Rebind();
        if (body?.Map == Target.Sam)
        {
            // The preview copies transforms, not the live player components.
            // Configure the original IK driver on our isolated animator.
            look = source.AddComponent<GenericIKLookAtTarget>();
            look.m_Head = animator.GetBoneTransform(HumanBodyBones.Head);
            look.m_LookAtTargetRequired = true;
            var weights = Interaction.NeckLook;
            look.m_Weight = weights.Weight;
            look.m_EyesWeight = weights.Eyes;
            look.m_BodyWeight = weights.Body;
            gaze = new GameObject("Neck break look target").transform;
            gaze.SetParent(source.transform, false);
            look.enabled = false;
        }
        if (stock != null && profile.Slot == Target.Player)
        {
            if (profile.Standing)
            {
                var left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                var right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                var across = (right.position - left.position).normalized;
                var forward = Vector3.Cross(across, Vector3.up).normalized;
                void Relax(Transform arm, HumanBodyBones lower, float side)
                {
                    var elbow = animator.GetBoneTransform(lower);
                    var direction = Vector3.down + across * side * .31f + forward * .07f;
                    arm.rotation = Quaternion.FromToRotation(elbow.position - arm.position, direction) * arm.rotation;
                }
                Relax(left, HumanBodyBones.LeftLowerArm, -1);
                Relax(right, HumanBodyBones.RightLowerArm, 1);
                yield break;
            }
        }
        poseRoot = profile.Slot switch
        {
            Target.Zara when !spider => source.transform.Find("HumanArmature"),
            Target.Inmate => HumanoidRig.Inmate(source.transform.Find("Rig/Armature/Hips"), out _).Root,
            _ => source.transform
        };
        if (!poseRoot) throw new InvalidDataException("Missing human skeleton.");
        if (stock == null && (action == null || body != null))
        {
            if (profile.Slot == Target.Corpse)
            {
                corpseRig = CorpseRig.Build(original, poseRoot);
                poseRoot = corpseRig.Root;
                humanScale = corpseRig.Scale;
            }
            else humanScale = animator.humanScale;
            if (!float.IsFinite(humanScale) || humanScale <= 0) throw new InvalidDataException("Invalid idle scale.");
            reader = new PoseHandle(corpseRig?.Avatar ?? animator.avatar, poseRoot);
        }
        yield return "bind source";
        graph = PlayableGraph.Create("VRM idle");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        if (profile.Slot == Target.Player && profile.Scene == PreviewScene.Idle)
        {
            // The player's standing clip alone lacks the flashlight arm pose.
            player = AnimatorControllerPlayable.Create(graph, controller);
            flashlight = player.GetLayerIndex("Flashlight Layer");
            if (flashlight <= 0 || !player.HasState(0, Animator.StringToHash(BaseIdle)) ||
                !player.HasState(flashlight, Animator.StringToHash(LightIdle)))
                throw new InvalidOperationException("Player idle layers unavailable.");
            for (int i = 1; i < player.GetLayerCount(); i++)
                player.SetLayerWeight(i, i == flashlight ? 1 : 0);
            motion = player.GetHandle();
        }
        else
        {
            inputs = new PlayableHandle[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                var playable = AnimationClipPlayable.Create(graph, clips[i]);
                playable.SetApplyFootIK(false);
                playable.SetApplyPlayableIK(look != null);
                inputs[i] = playable.GetHandle();
            }
            motion = inputs[0];
            if (profile.Track is { Length: > 1 })
            {
                motion = AnimationMixerPlayable.Create(graph, inputs.Length).GetHandle();
                for (int i = 0; i < inputs.Length; i++)
                    if (!graph.ConnectInternal(inputs[i], 0, motion, i))
                        throw new InvalidOperationException("Cannot connect ending clip " + clips[i].name);
            }
        }
        output = AnimationPlayableOutput.Create(graph, "Pose", animator).GetHandle();
        output.SetSourcePlayable(motion, 0);
        output.SetWeight(1);
        if (profile.Slot != Target.Player && action?.SocketClip != null)
        {
            var socket = original.transform.Find(Interaction.Socket).GetComponent<Animator>();
            socketClip = socket.runtimeAnimatorController.animationClips.Single(c => c && c.name == action.SocketClip);
            var target = Socket.gameObject.AddComponent<Animator>();
            target.fireEvents = false;
            target.applyRootMotion = false;
            target.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            socketMotion = AnimationClipPlayable.Create(graph, socketClip).GetHandle();
            var socketOutput = AnimationPlayableOutput.Create(graph, "Pickup", target).GetHandle();
            socketOutput.SetSourcePlayable(socketMotion, 0);
            socketOutput.SetWeight(1);
        }
        graph.Play();
    }

    private (Vector3 Point, Quaternion Rotation) VictimRoot(Interaction action, float time)
    {
        var pose = action.Placement(time);
        var basis = action.Attached(time) ? Socket : Root;
        return (basis.TransformPoint(new Vector3(pose.X, pose.Y, pose.Z)),
            basis.rotation * Quaternion.Euler(pose.Pitch, pose.Yaw, pose.Roll));
    }

    // Return a world-space root for the paired stage. In solo view the same
    // event targets are projected onto the isolated player's source skeleton.
    internal (Vector3 Point, Quaternion Rotation) SampleAction(IdlePreview monster, float time, PoseHandle writer)
    {
        var action = Profile.Sequence.Action;
        if (time >= action.Release && fall == null)
        {
            float before = MathF.BitDecrement(action.Release);
            monster.Sample(null, before);
            Sample(null, before);
            var (point, rotation) = monster.VictimRoot(action, before);
            var inverse = Quaternion.Inverse(monster.Root.rotation);
            var origin = inverse * (point - monster.Root.position);
            var facing = inverse * rotation;
            Vector3 Impact() => Quaternion.Inverse(rotation) * (monster.eventPoint.position - point);
            var first = Vector3.zero;
            var second = Vector3.zero;
            if (action.BatAttack)
            {
                first = Impact();
                monster.Sample(null, Interaction.SecondHit);
                second = Impact();
            }
            fall = new PreviewFall(PhysicsSource, Root, origin, facing, action.BatAttack, first, second);
        }
        monster.Sample(null, time);
        var placement = time >= action.Release
            ? (Point: monster.Root.position + monster.Root.rotation * fall.Origin, Rotation: monster.Root.rotation * fall.Facing)
            : monster.VictimRoot(action, time);
        if (look)
        {
            bool enabled = action.TurnsHead(time);
            if (enabled)
                gaze.localPosition = Quaternion.Inverse(placement.Rotation) * (monster.eventPoint.position - placement.Point);
            look.m_LookAtTarget = enabled ? gaze : null;
            look.enabled = enabled;
        }
        Sample(writer, time);
        return placement;
    }

    public void Sample(PoseHandle writer, float seconds)
    {
        // Looping clips wrap exactly at length. Hold their last sample at the end.
        float time = Math.Min(seconds, MathF.BitDecrement(length));
        if (flashlight >= 0)
        {
            player.Play(BaseIdle, 0, time / length);
            player.Play(LightIdle, flashlight, time / length);
        }
        else if (Profile.Track is { } cues)
        {
            var (active, weight) = Cue.BlendAt(cues, seconds);
            for (int i = 0; i < cues.Length; i++)
            {
                float mix = i == active ? weight : i == active - 1 ? 1 - weight : 0;
                if (inputs.Length > 1) motion.SetInputWeight(i, mix);
                if (mix > 0)
                    inputs[i].SetTime(Cue.SampleTime(cues[i].TimeAt(seconds), durations[i], clips[i].isLooping));
            }
        }
        else
        {
            int index = 0;
            if (Profile.Sequence?.Action is { } action && Profile.Slot == Target.Player)
                (index, time) = action.BodyAt(seconds, durations);
            if (index != current)
            {
                current = index;
                motion = inputs[index];
                output.SetSourcePlayable(motion, 0);
            }
            motion.SetTime(Cue.SampleTime(time, durations[index], clips[index].isLooping));
            if (socketClip)
            {
                var pickup = Profile.Sequence.Action;
                float elapsed = pickup.Scene == PreviewScene.Carry ? socketClip.length : seconds - pickup.Contact;
                socketMotion.SetTime(Cue.SampleTime(elapsed, socketClip.length, false));
            }
        }
        graph.Evaluate(0);
        if (bat) bat.gameObject.SetActive(Profile.Sequence.Action.BatVisible(seconds));
        // Reproduce PlayerPickedUpAnchor.LateUpdate without copying gameplay components.
        if (anchor && !socketClip) Socket.position = anchor.position;
        if (fall != null && Profile.Sequence.Action is { } currentAction && seconds >= currentAction.Release)
            fall.Apply(Root, seconds - currentAction.Release);
        if (writer == null) return;
        corpseRig?.Pose.Capture();
        Transfer(reader, poseRoot, humanScale, writer);
    }

    internal void Transfer(PoseHandle sourcePose, Transform poseRoot, float humanScale, PoseHandle writer)
    {
        var position = Vector3.zero;
        var rotation = Quaternion.identity;
        sourcePose.Get(ref position, ref rotation, muscles);
        var inverse = Quaternion.Inverse(poseRoot.localRotation);
        position = inverse * (position - poseRoot.localPosition / humanScale);
        rotation = inverse * rotation;
        writer.Set(ref position, ref rotation, muscles);
    }

    public void Dispose()
    {
        fall?.Dispose();
        if (graph.IsValid()) graph.Destroy();
        reader?.Dispose();
        corpseRig?.Dispose();
        if (source) Object.Destroy(source);
        if (bundle) bundle.Unload(true);
    }
}
