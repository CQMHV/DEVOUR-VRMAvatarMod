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
    private readonly PoseHandle reader, writer;
    private readonly Il2CppStructArray<float> muscles = new(HumanTrait.MuscleCount);
    private readonly bool preview;
    private readonly string outfit;
    private readonly List<Renderer> parts = new();
    private readonly List<Renderer> suppressed = new();
    private readonly Transform srcHip, dstHip;
    private readonly SpringPlayer springs;
    private readonly Blink blink = new();
    private bool visible, reported, disposed;

    public bool Matches(CharacterLoader player) =>
        loader && player == loader && loader.hasLoadedOutfit && outfit == loader.loadedOutfit &&
        animator && animator.avatar == sourceAvatar && anchor && srcHip && dstHip &&
        loader.hipsTransform == srcHip && parts[0];

    public AvatarView(CharacterLoader player, ModelAssets model)
        : this(player.behaviour.animator, player.skinnedMeshRenderers, model, player) { }

    public AvatarView(Animator animator, IEnumerable<SkinnedMeshRenderer> skins, ModelAssets model, CharacterLoader player = null)
    {
        loader = player;
        preview = !player;
        outfit = preview ? null : player.loadedOutfit;
        if (!animator || !animator.isHuman) throw new InvalidDataException("Expected a humanoid player.");
        this.animator = animator;
        sourceAvatar = animator.avatar;
        srcHip = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (!srcHip || (!preview && player.hipsTransform != srcHip)) throw new InvalidDataException("Player skeleton not ready.");
        foreach (var skin in skins)
            if (skin && skin.sharedMesh) parts.Add(skin);
        if (parts.Count == 0) throw new InvalidDataException("Player outfit has no skin.");

        anchor = new GameObject(ModInfo.Title);
        anchor.SetActive(false);
        try
        {
            // Build on a detached root so Unity never adds any game bones to the VRM avatar.
            var root = anchor.transform;
            var (nodes, target) = model.Instantiate(root, parts[0].gameObject.layer, blink);
            dstHip = target[BoneSlot.Hips];
            var description = AvatarDefinition.Describe(root, nodes, model.Parts);
            targetAvatar = PoseHandle.Build(anchor, description);
            targetAvatar.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            float height = model.RestTop(nodes, root);
            if (!float.IsFinite(height) || height <= 0) throw new InvalidDataException("Invalid avatar height.");
            float scale = animator.humanScale * (preview ? 1.72f : 1.84f) / height;
            if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid avatar scale.");
            root.SetParent(animator.transform, false);
            root.localScale = Vector3.one * scale;
            reader = new PoseHandle(sourceAvatar, animator.transform);
            writer = new PoseHandle(targetAvatar, root);
            if (model.Springs is { Segments.Length: > 0 } rig)
                springs = new SpringPlayer(rig, nodes, Mathf.Abs(root.lossyScale.x));
            Plugin.Logger.LogInfo($"Humanoid {sourceAvatar.name}, {target.Count} mapped bones, {muscles.Length} muscles, scale {scale:F3}, preview={preview}.");
        }
        catch { Dispose(); throw; }
    }

    public void Animate(bool show)
    {
        if (!show || !anchor || !animator || !srcHip || !dstHip || !targetAvatar ||
            animator.avatar != sourceAvatar || (!preview && (!loader || !loader.hasLoadedOutfit)))
        {
            Hide();
            return;
        }
        var body = Vector3.zero;
        var rotation = Quaternion.identity;
        reader.Get(ref body, ref rotation, muscles);
        // The sampled pose includes the animator root transform, but not its parents.
        // Remove it once. The VRM already inherits the entire hierarchy.
        var root = animator.transform;
        float humanScale = animator.humanScale;
        var inverse = Quaternion.Inverse(root.localRotation);
        body = inverse * (body - root.localPosition / humanScale);
        rotation = inverse * rotation;
        writer.Set(ref body, ref rotation, muscles);
        if (!reported)
        {
            reported = true;
            Plugin.Logger.LogInfo($"Humanoid transfer: normalized height={body.y:F3}, hip distance={(srcHip.position-dstHip.position).magnitude:F3}, hip angular difference={Quaternion.Angle(srcHip.rotation,dstHip.rotation):F1}.");
        }
        springs?.Animate(dstHip.position, Time.deltaTime, !visible);
        blink.Animate(Time.deltaTime);
        if (visible) return;
        anchor.SetActive(true);
        visible = true;
        foreach (var part in parts)
        {
            if (!part || part.forceRenderingOff) continue;
            suppressed.Add(part);
            part.forceRenderingOff = true;
        }
    }

    public void Hide()
    {
        if (!visible) return;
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
        writer?.Dispose();
        reader?.Dispose();
        if (targetAvatar) Object.Destroy(targetAvatar);
        if (anchor) Object.Destroy(anchor);
    }
}

