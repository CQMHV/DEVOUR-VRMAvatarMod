// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

internal sealed class AvatarView : IDisposable
{
    private readonly GameObject anchor;
    private readonly CharacterLoader loader;
    private readonly Animator animator;
    private readonly Avatar sourceAvatar, targetAvatar;
    private readonly CorpseRig corpseRig;
    private readonly Transform corpseArm, corpseLeg;
    private readonly DollBehaviour doll;
    private readonly Transform dollHead;
    private readonly Vector3 headScale;
    private readonly PoseHandle reader, writer;
    private readonly Il2CppStructArray<float> muscles = new(HumanTrait.MuscleCount);
    private readonly bool preview;
    private readonly string outfit;
    private readonly List<Renderer> parts = new();
    private readonly List<Renderer> suppressed = new();
    private readonly Transform srcHip, dstHip, poseRoot;
    private readonly bool inmate;
    private readonly float humanScale;
    private readonly SpringPlayer springs;
    private readonly FacePlayer face = new();
    private readonly MonsterDissolve dissolve;
    private readonly MonsterScaleTrace scaleTrace;
    private bool visible, disposed;
    private readonly int layer;
    public SpringPlayer InteractiveSprings
    {
        get
        {
            if (disposed || !visible || !anchor || !anchor.activeInHierarchy || springs == null) return null;
            var entity = loader ? loader.entity : null;
            springs.Entity = entity && entity.IsAttached ? entity.NetworkId.PackedValue : 0;
            return springs;
        }
    }
    public int AvatarLayer => visible && anchor ? layer : -1;

    public bool Matches(CharacterLoader player)
    {
        if (!SameRig(player) || !loader.hasLoadedOutfit || outfit != loader.loadedOutfit) return false;
        // A lobby refresh may swap the renderers without changing outfit or animator.
        var skins = player.skinnedMeshRenderers;
        if (skins == null) return false;
        int index = 0;
        foreach (var skin in skins)
        {
            if (!skin || !skin.sharedMesh) continue;
            if (index >= parts.Count || parts[index++] != skin) return false;
        }
        return index == parts.Count;
    }

    public bool SameRig(CharacterLoader player) =>
        loader && player == loader && loader.behaviour && loader.behaviour.animator == animator &&
        animator && animator.avatar == sourceAvatar && anchor && srcHip && dstHip &&
        loader.hipsTransform == srcHip && parts[0];

    public AvatarView(CharacterLoader player, ModelAssets model)
        : this(player.behaviour.animator, player.skinnedMeshRenderers, model, player) { }

    public AvatarView(Animator animator, IEnumerable<SkinnedMeshRenderer> skins, ModelAssets model, CharacterLoader player = null,
        bool sceneBody = false, Renderer[] accessories = null, SkinnedMeshRenderer[] monsterParts = null,
        HumanoidRig? skeleton = null, DollBehaviour doll = null)
    {
        loader = player;
        preview = !player;
        outfit = preview ? null : player.loadedOutfit;
        this.doll = doll;
        bool corpse = animator && !animator.isHuman && animator.avatar && animator.avatar.name == "CorpseAvatar";
        if (!animator || (!animator.isHuman && !corpse)) throw new InvalidDataException("Expected a humanoid player.");
        this.animator = animator;
        sourceAvatar = animator.avatar;
        (poseRoot, srcHip) = skeleton ?? new HumanoidRig(animator.transform, corpse ? CorpseRig.Hips(animator) : animator.GetBoneTransform(HumanBodyBones.Hips));
        if (!srcHip || (!preview && player.hipsTransform != srcHip)) throw new InvalidDataException("Player skeleton not ready.");
        inmate = sourceAvatar && MonsterSceneRole.Slot(sourceAvatar.name) == Target.Inmate;
        float armatureScale = 1f;
        if (inmate) poseRoot = HumanoidRig.Inmate(srcHip, out armatureScale).Root;
        foreach (var skin in skins)
            if (skin && skin.sharedMesh) parts.Add(skin);
        if (parts.Count == 0) throw new InvalidDataException("Player outfit has no skin.");

        if (accessories != null)
            foreach (var item in accessories)
                if (item) parts.Add(item);
        anchor = new GameObject(ModInfo.Title);
        anchor.SetActive(false);
        try
        {
            // Build on a detached root so Unity never adds any game bones to the VRM avatar.
            var root = anchor.transform;
            if (monsterParts != null) dissolve = new MonsterDissolve(monsterParts);
            layer = parts[0].gameObject.layer;
            var (nodes, target, height) = model.Instantiate(root, layer, face, dissolve);
            dstHip = target[BoneSlot.Hips];
            var description = AvatarDefinition.Describe(root, nodes, model.Parts);
            targetAvatar = PoseHandle.Build(anchor, description);
            targetAvatar.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            if (!float.IsFinite(height) || height <= 0) throw new InvalidDataException("Invalid avatar height.");
            if (doll)
            {
                dollHead = target[BoneSlot.Head];
                headScale = dollHead.localScale;
            }
            if (corpse)
            {
                corpseRig = CorpseRig.Build(animator, poseRoot);
                humanScale = corpseRig.Scale;
                corpseArm = target[BoneSlot.LeftArm];
                corpseLeg = target[BoneSlot.LeftUpLeg];
            }
            else humanScale = animator.humanScale;
            float scale = humanScale * armatureScale * (preview && !sceneBody ? 1.72f : 1.84f) / height;
            if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid avatar scale.");
            // Inherit the pose root's authored scale once, including Zara's human armature.
            root.SetParent(poseRoot, false);
            root.localScale = Vector3.one * scale;
            reader = new PoseHandle(corpseRig?.Avatar ?? sourceAvatar, corpseRig?.Root ?? poseRoot);
            writer = new PoseHandle(targetAvatar, root);
            if (monsterParts != null)
            {
                scaleTrace = new MonsterScaleTrace(animator, poseRoot, srcHip, root, dstHip,
                    monsterParts, model.ModelId, height, humanScale);
                scaleTrace.Sample(true);
            }
            if (model.Springs is { Segments.Length: > 0 } rig)
                springs = new SpringPlayer(rig, nodes, Mathf.Abs(root.lossyScale.x), root, height, model.ModelId);
        }
        catch { Dispose(); throw; }
    }

    public void Animate(bool show, bool grabbed = false, bool refreshingOutfit = false,
        PlayerFace expression = PlayerFace.Normal, CharacterLoader speaker = null)
    {
        if (!show || !anchor || !animator || !poseRoot || !srcHip || !dstHip || !targetAvatar ||
            animator.avatar != sourceAvatar || (!preview && (!loader || (!loader.hasLoadedOutfit && !refreshingOutfit))))
        {
            Hide();
            return;
        }
        var body = Vector3.zero;
        var rotation = Quaternion.identity;
        corpseRig?.Pose.Capture();
        reader.Get(ref body, ref rotation, muscles);
        // The sampled pose includes the pose root transform, but not its parents.
        // Remove it once. The VRM already inherits the entire hierarchy.
        var root = corpseRig?.Root ?? poseRoot;
        var inverse = Quaternion.Inverse(root.localRotation);
        body = inverse * (body - root.localPosition / humanScale);
        rotation = inverse * rotation;
        writer.Set(ref body, ref rotation, muscles);
        if (inmate) HumanoidRig.AlignSeat(anchor.transform, srcHip, dstHip);
        corpseRig?.Observe(animator, corpseArm, corpseLeg);
        if (doll && dollHead && doll.HeadRenderers is { Length: > 0 } heads)
            dollHead.localScale = heads.Any(h => h && h.enabled && h.gameObject.activeInHierarchy)
                ? headScale : headScale * .0001f;
        springs?.Animate(dstHip.position, Time.deltaTime, !visible);
        if (loader) expression = FacePlayer.Live(loader.behaviour);
        face.Animate(loader ? loader : speaker, Time.deltaTime, !visible, expression);
        dissolve?.Tick();
        bool wasVisible = visible;
        if (!visible)
        {
            anchor.SetActive(true);
            visible = true;
        }
        scaleTrace?.Sample(false);
        if (wasVisible && !grabbed && !loader) return;
        // Execution events can restore individual skins without changing the rig.
        foreach (var part in parts)
        {
            if (!part || part.forceRenderingOff) continue;
            if (!suppressed.Contains(part)) suppressed.Add(part);
            part.forceRenderingOff = true;
        }
    }

    public void Hide()
    {
        if (!visible) return;
        dissolve?.Reset();
        if (anchor) anchor.SetActive(false);
        foreach (var part in suppressed)
            if (part) part.forceRenderingOff = false;
        suppressed.Clear();
        visible = false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Hide();
        dissolve?.Dispose();
        writer?.Dispose();
        reader?.Dispose();
        corpseRig?.Dispose();
        if (targetAvatar) Object.Destroy(targetAvatar);
        if (anchor) Object.Destroy(anchor);
    }
}

