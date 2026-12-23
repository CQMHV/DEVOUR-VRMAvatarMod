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

// Sample only the authored idle on a private skeleton. Never instantiate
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
    private float start;
    private const string BaseIdle = "Base Layer.Idle.Idle";
    private const string LightIdle = "Flashlight Layer.Flashlight";

    public IdleProfile Profile { get; }
    internal IdlePreview(IdleProfile profile) => Profile = profile;

    // Each MoveNext runs on Unity's main thread. No game objects are created
    // by a worker and the caller may dispose a partly prepared source.
    internal IEnumerator<string> Prepare(StockPreview stock)
    {
        var profile = Profile;
        var request = Resources.LoadAsync("BoltPrefabDatabase", Il2CppType.Of<PrefabDatabase>());
        while (!request.isDone) yield return "database";
        var database = request.asset?.TryCast<PrefabDatabase>();
        if (!database) throw new InvalidOperationException("Missing Bolt prefab database.");
        var prefab = database.Prefabs.FirstOrDefault(p => p && p.name == profile.Prefab);
        if (!prefab) throw new InvalidOperationException("Missing prefab " + profile.Prefab);
        var original = prefab.GetComponentsInChildren<Animator>(true).FirstOrDefault(a =>
            a && a.avatar && a.runtimeAnimatorController && a.runtimeAnimatorController.name == profile.Controller);
        if (!original) throw new InvalidOperationException("Missing idle controller " + profile.Controller);
        var controller = original.runtimeAnimatorController;
        var clip = controller.animationClips.FirstOrDefault(c => c && c.name == profile.Clip);
        if (!clip || !float.IsFinite(clip.length) || clip.length <= 0)
            throw new InvalidOperationException("Missing idle clip " + profile.Clip);
        length = clip.length;
        source = new GameObject("VRM pose source");
        source.SetActive(false);
        yield return "resolve clip";
        var copies = stock == null ? null : new Dictionary<int, Transform> { [original.transform.GetInstanceID()] = source.transform };
        var parents = new Stack<(Transform Original, Transform Copy, int Next)>();
        parents.Push((original.transform, source.transform, 0));
        var slice = Stopwatch.StartNew();
        while (parents.TryPop(out var pair))
        {
            if (pair.Next >= pair.Original.childCount) continue;
            var child = pair.Original.GetChild(pair.Next);
            parents.Push((pair.Original, pair.Copy, pair.Next + 1));
            var node = new GameObject(child.name).transform;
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
        if (stock != null)
            foreach (var step in stock.Prepare(profile.Slot, original, copies)) yield return step;
        var animator = source.AddComponent<Animator>();
        animator.avatar = original.avatar;
        animator.applyRootMotion = false;
        animator.fireEvents = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        source.SetActive(true);
        animator.Rebind();
        poseRoot = profile.Slot switch
        {
            Target.Zara => source.transform.Find("HumanArmature"),
            Target.Inmate => HumanoidRig.Inmate(source.transform.Find("Rig/Armature/Hips"), out _).Root,
            _ => source.transform
        };
        if (!poseRoot) throw new InvalidDataException("Missing human skeleton.");
        if (stock == null)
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
        if (profile.Slot == Target.Player)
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
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            motion = playable.GetHandle();
        }
        var output = AnimationPlayableOutput.Create(graph, "Pose", animator).GetHandle();
        output.SetSourcePlayable(motion, 0);
        output.SetWeight(1);
        graph.Play();
        start = Time.unscaledTime;
    }

    public void Sample(PoseHandle writer)
    {
        float time = (Time.unscaledTime - start) % length;
        if (flashlight >= 0)
        {
            player.Play(BaseIdle, 0, time / length);
            player.Play(LightIdle, flashlight, time / length);
        }
        else motion.SetTime(time);
        graph.Evaluate(0);
        if (writer == null) return;
        var position = Vector3.zero;
        var rotation = Quaternion.identity;
        corpseRig?.Pose.Capture();
        reader.Get(ref position, ref rotation, muscles);
        var inverse = Quaternion.Inverse(poseRoot.localRotation);
        position = inverse * (position - poseRoot.localPosition / humanScale);
        rotation = inverse * rotation;
        writer.Set(ref position, ref rotation, muscles);
    }

    public void Dispose()
    {
        if (graph.IsValid()) graph.Destroy();
        reader?.Dispose();
        corpseRig?.Dispose();
        if (source) Object.Destroy(source);
    }
}
