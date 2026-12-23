// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

// One asset set per selected model. Each live animator has independent pose handles.
internal sealed class MonsterGroup(string kind) : IDisposable
{
    private readonly Dictionary<int, MonsterBinding> bindings = new();
    private readonly Dictionary<int, Animator> waiting = new();
    private readonly HashSet<int> seen = new();
    private readonly Dictionary<int, BindingRetry> retries = new();
    private BindingRetry loadRetry;
    private Entry entry;
    private Task<(Model Data, bool[][] Masks)> pending;
    private bool[][] masks;
    private readonly Dictionary<int, DollHeadView> heads = new();
    private ModelAssets assets;
    public bool HasBody => bindings.Count > 0;
    public bool Ready => assets != null;
    public bool LoadCompleted => pending is { IsCompleted: true };

    public void Set(Entry model)
    {
        if (model != entry || (Ready && !assets.IsUsable))
        {
            Dispose();
            entry = model;
        }
        if (entry == null || Ready || loadRetry?.Waiting == true) return;
        pending ??= Task.Run(() =>
        {
            var data = model.Load();
            return (data, DollGeometry.Masks(data));
        });
        if (pending is not { IsCompleted: true } load) return;
        pending = null;
        try
        {
            var result = load.GetAwaiter().GetResult();
            assets = new ModelAssets(result.Data);
            masks = result.Masks;
            loadRetry = null;
        }
        catch (Exception e) { (loadRetry ??= new()).Fail($"[Monster] {kind} load failed", e); }
    }

    // Directors can enable a rig for just a few frames. Discover it while
    // inactive and defer pose handles until Unity initializes the humanoid.
    public void Watch(Animator rig)
    {
        if (NeedsBinding(rig, out int key)) waiting[key] = rig;
    }

    private bool NeedsBinding(Animator rig, out int key, HumanoidRig? skeleton = null, GameObject form = null,
        Target? slot = null, Behaviour enemy = null)
    {
        key = rig.GetInstanceID();
        if (!seen.Add(key)) return false;
        if (bindings.TryGetValue(key, out var current))
        {
            if (current.Matches(rig, skeleton, form, slot, enemy)) return false;
            current.Dispose();
            bindings.Remove(key);
        }
        return true;
    }

    public void TrackHead(GameObject head)
    {
        int key = head.GetInstanceID();
        if (!seen.Add(key) || heads.ContainsKey(key) || Waiting(key)) return;
        try
        {
            heads.Add(key, new DollHeadView(head, assets, masks));
            retries.Remove(key);
        }
        catch (Exception e) { Retry(key, e); }
    }

    public void TrackBoss(Target slot, SurvivalAzazelBehaviour boss)
    {
        var zara = boss.GetComponent<AzazelZaraBehaviour>();
        var rig = boss.animator;
        if (!zara)
        {
            Track(slot, boss, rig, boss.bodyRenderers, boss.eyesRenderers);
            return;
        }

        // Zara's inherited body and eye arrays belong to the spider. The human
        // mesh LODs and the skeleton are siblings under the shared Animator.
        var form = zara.humanForm;
        if (!rig || !form || !form.activeInHierarchy || !zara.humanAvatar || rig.avatar != zara.humanAvatar) return;
        var hip = rig.transform.Find("HumanArmature/hip.001");
        if (!hip || !hip.gameObject.activeInHierarchy) return;
        var skeleton = new HumanoidRig(hip.parent, hip);
        var hats = zara.santaHatRenderers?.Where(x => x && x.transform.IsChildOf(hip))
            .Cast<Renderer>().ToArray();
        Track(slot, boss, rig, form.GetComponentsInChildren<SkinnedMeshRenderer>(true), null, hats, skeleton, form);
    }

    public void Track(Target slot, Behaviour enemy, Animator rig, IEnumerable<SkinnedMeshRenderer> body,
        IEnumerable<SkinnedMeshRenderer> eyes, Renderer[] extras = null, HumanoidRig? skeleton = null, GameObject form = null)
    {
        if (!rig || !rig.avatar || !rig.avatar.isHuman || body == null) return;
        // A physics handoff can disable both components without removing the skeleton.
        if (!NeedsBinding(rig, out int key, skeleton, form, slot, enemy) || Waiting(key)) return;
        if (rig.isActiveAndEnabled && !rig.isInitialized) return;
        try
        {
            var parts = body.Where(x => x && x.sharedMesh).ToArray();
            if (parts.Length == 0) return;
            var skins = parts.Concat(eyes ?? Array.Empty<SkinnedMeshRenderer>()).Distinct().ToArray();
            var view = new AvatarView(rig, skins, assets, sceneBody: true, accessories: extras,
                monsterParts: parts, skeleton: skeleton, doll: enemy as DollBehaviour);
            bindings.Add(key, new(rig, rig.avatar, parts, view, slot, enemy, skins, extras, skeleton, form));
        }
        catch (Exception e) { Retry(key, e); }
    }

    private bool Waiting(int key) => retries.TryGetValue(key, out var retry) && retry.Waiting;

    private void Retry(int key, Exception e)
    {
        if (!retries.TryGetValue(key, out var retry)) retries[key] = retry = new();
        retry.Fail($"[Monster] {kind} binding failed", e);
    }

    public void Sweep(Catalog catalog, MonsterOutfits choice)
    {
        foreach (var key in retries.Keys.Where(x => !seen.Contains(x)).ToArray())
            retries.Remove(key);
        foreach (var key in waiting.Keys.Where(x => !seen.Contains(x) || bindings.ContainsKey(x)).ToArray())
            waiting.Remove(key);
        foreach (var key in bindings.Keys.Where(x => !seen.Contains(x)).ToArray())
        {
            var item = bindings[key];
            if (item.KeepBody(catalog, choice, entry)) continue;
            item.Dispose();
            bindings.Remove(key);
        }
        foreach (var key in heads.Keys.Where(x => !seen.Contains(x)).ToArray())
        {
            heads[key].Dispose();
            heads.Remove(key);
        }
        seen.Clear();
    }

    public void Animate()
    {
        foreach (var (key, head) in heads)
        {
            try { head.Animate(); }
            catch (Exception e)
            {
                heads.Remove(key);
                head.Dispose();
                Retry(key, e);
            }
        }
        foreach (var (key, rig) in waiting)
        {
            if (!rig || !rig.isActiveAndEnabled || !rig.isInitialized || !rig.avatar ||
                (!rig.isHuman && rig.avatar.name != "CorpseAvatar") ||
                bindings.ContainsKey(key) || Waiting(key)) continue;
            try
            {
                var parts = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(x => x && x.sharedMesh && x.GetComponentInParent<Animator>(true) == rig).ToArray();
                if (!parts.Any(x => x.enabled && x.gameObject.activeInHierarchy)) continue;
                var extras = rig.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(x => x && MonsterSceneRole.IsAccessory(x.name) &&
                        x.GetComponentInParent<Animator>(true) == rig).Cast<Renderer>().ToArray();
                var view = new AvatarView(rig, parts, assets, sceneBody: true, accessories: extras, monsterParts: parts);
                bindings.Add(key, new(rig, rig.avatar, parts, view));
                waiting.Remove(key);
            }
            catch (Exception e) { Retry(key, e); }
        }
        foreach (var (key, item) in bindings)
        {
            try
            {
                if (item.Animate(assets)) retries.Remove(key);
            }
            catch (Exception e)
            {
                bindings.Remove(key);
                item.Dispose();
                Retry(key, e);
            }
        }
    }

    public void Dispose()
    {
        foreach (var item in bindings.Values) item.Dispose();
        foreach (var head in heads.Values) head.Dispose();
        heads.Clear();
        masks = null;
        bindings.Clear();
        waiting.Clear();
        retries.Clear();
        loadRetry = null;
        seen.Clear();
        assets?.Dispose();
        assets = null;
        if (pending != null)
            _ = pending.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        pending = null;
        entry = null;
    }
}
