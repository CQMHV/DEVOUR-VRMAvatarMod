// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

// Own one actor's pose reader and restore its animation settings independently
// of other actors that share the same model assets.
internal sealed class MonsterBinding(Animator original, Avatar avatar, SkinnedMeshRenderer[] parts,
    AvatarView view, Target? slot = null, Behaviour enemy = null, SkinnedMeshRenderer[] skins = null, Renderer[] extras = null,
    HumanoidRig? skeleton = null, GameObject form = null) : IDisposable
{
    private AvatarView current = view;
    private readonly Animator rig = original;
    private Animator source = original;

    public bool Matches(Animator actor, HumanoidRig? body, GameObject activeForm, Target? selected, Behaviour controller) =>
        rig == actor && avatar == actor.avatar && skeleton == body && form == activeForm &&
        slot == selected && enemy == controller && parts.Any(x => x);

    private bool SourceActive => source && source.gameObject.activeInHierarchy &&
        (form is null || (form && form.activeInHierarchy && skeleton is { } selected &&
            selected.Root && selected.Hip && selected.Hip.gameObject.activeInHierarchy));

    private SkinnedMeshRenderer VisibleBody()
    {
        if (rig && rig.avatar == avatar)
            foreach (var part in parts)
                if (part && part.enabled && part.gameObject.activeInHierarchy) return part;
        return null;
    }

    // Destroyed AI can leave a visible ragdoll. Only its own selection can retain it.
    public bool KeepBody(Catalog catalog, MonsterOutfits choice, Entry entry) =>
        slot is { } target && !enemy && catalog.Find(choice.Resolve(target)) == entry &&
        SourceActive && VisibleBody();

    private AnimatorCullingMode? savedCulling;

    public bool Animate(ModelAssets assets)
    {
        var body = VisibleBody();
        if (body && slot.HasValue) FollowBody(body, assets);
        bool show = body && SourceActive;
        // Suppressing the native meshes must not stop bone updates. Release
        // the override when physics takes over, but keep sampling its pose.
        if (show && source == rig && rig.isActiveAndEnabled)
        {
            var mode = rig.cullingMode;
            if (mode != AnimatorCullingMode.AlwaysAnimate)
            {
                savedCulling = mode;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
        }
        else RestoreCulling();
        current.Animate(show);
        return show;
    }

    private void RestoreCulling()
    {
        if (savedCulling is not { } mode) return;
        if (rig && rig.cullingMode == AnimatorCullingMode.AlwaysAnimate)
            rig.cullingMode = mode;
        savedCulling = null;
    }

    public void Dispose()
    {
        RestoreCulling();
        current.Dispose();
    }

    private void FollowBody(SkinnedMeshRenderer body, ModelAssets assets)
    {
        // PoseHandle reads transforms directly, including physics on the original bones.
        // Only switch roots for a separate skeleton driving the visible skin.
        if (enemy is not SurvivalDemonBehaviour demon || !demon) return;
        var bone = body.rootBone;
        var next = rig;
        if (bone)
        {
            var candidate = bone.GetComponentInParent<Animator>(true);
            // A settled corpse can become kinematic again without changing skins.
            if (candidate && candidate == source) return;
            if (candidate && candidate != rig && candidate.avatar && candidate.avatar.isHuman &&
                !candidate.GetComponentInParent<CharacterLoader>(true) &&
                !candidate.GetComponentInParent<CutsceneCharacterLoader>(true) &&
                demon.rigRigidbodies is { } bodies && bodies.Any(rb => rb && !rb.isKinematic &&
                    rb.gameObject.activeInHierarchy && rb.transform.IsChildOf(candidate.transform)))
                next = candidate;
        }
        if (next == source) return;
        var replacement = new AvatarView(next, skins, assets, sceneBody: true, accessories: extras, monsterParts: parts);
        current.Dispose();
        current = replacement;
        source = next;
    }
}
