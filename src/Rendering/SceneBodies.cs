// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using HarmonyLib;
using Photon.Bolt;
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

// These bodies have their own animators and no network entity of their own.
internal static class SceneBodies
{
    private static readonly Harmony Hooks = new(ModInfo.Id + ".bodies");
    private static readonly Dictionary<int, Body> bodies = new();
    private static readonly Dictionary<int, Selection> choices = new();
    private sealed record Selection(CharacterLoader Player, nint State, int Connection, Entry Model);
    private static bool warned;

    public static void Install()
    {
        void After(Type type, string method, string callback)
        {
            try
            {
                var original = AccessTools.Method(type, method) ?? throw new MissingMethodException(method);
                Hooks.Patch(original, postfix: new HarmonyMethod(typeof(SceneBodies), callback));
            }
            catch (Exception e) { Plugin.Logger.LogWarning($"[Body] {method} unavailable: {e.GetType().Name}"); }
        }

        After(typeof(SurvivalAzazelBehaviour), "OnPlayerPickedUpEvent", nameof(PickedUp));
        After(typeof(SurvivalAzazelBehaviour), "OnKnockoutGrabRagdollEvent", nameof(Grab));
        After(typeof(SurvivalAzazelBehaviour), "KnockoutSwitchRenderersBack", nameof(Released));
        After(typeof(CutsceneCharacterLoader), "LoadOutfit", nameof(Cutscene));
    }

    public static void Remember(CharacterLoader player, Entry model)
    {
        if (!player) return;
        try
        {
            int key = player.GetInstanceID();
            foreach (var stale in choices.Where(x => !x.Value.Player).Select(x => x.Key).ToArray())
                choices.Remove(stale);
            if (!player.entity || !player.entity.IsAttached || player.state is not { } state) return;
            choices[key] = new(player, state.Pointer, state.ConnectionId, model);
        }
        catch (Exception e)
        {
            if (!warned) Warn("track", e);
            warned = true;
        }
    }

    private static void Warn(string action, Exception e) =>
        Plugin.Logger.LogWarning($"[Body] {action}: {e.GetType().Name}");

    private static void PickedUp(SurvivalAzazelBehaviour __instance, BoltEntity __0, BoltEntity __1)
    {
        try
        {
            if (__instance && __0 && __instance.entity == __0) Grab(__instance, __1);
        }
        catch (Exception e) { Warn("pickup", e); }
    }

    private static void Grab(SurvivalAzazelBehaviour __instance, BoltEntity __0)
    {
        try
        {
            if (!__instance || !__0) return;
            int key = __instance.GetInstanceID();
            var player = __0.GetComponent<CharacterLoader>();
            Entry model = player ? choices.GetValueOrDefault(player.GetInstanceID())?.Model : null;
            Replace(key, model, __instance, null, null);
        }
        catch (Exception e) { Warn("grab", e); }
    }

    private static void Released(SurvivalAzazelBehaviour __instance)
    {
        try { if (__instance) Remove(__instance.GetInstanceID()); }
        catch (Exception e) { Warn("release", e); }
    }

    private static void Cutscene(CutsceneCharacterLoader __instance, IPlayerState __1, Transform __2)
    {
        try
        {
            if (!__instance || __1 == null) return;
            var candidates = choices.Values.Where(x => x.Player).ToArray();
            int match = BodyIdentity.Match(candidates.Select(x => (x.State, x.Connection)).ToArray(),
                __1.Pointer, __1.ConnectionId);
            Replace(__instance.GetInstanceID(), match < 0 ? null : candidates[match].Model,
                null, __instance, __2);
        }
        catch (Exception e) { Warn("cutscene", e); }
    }

    private static void Replace(int key, Entry model, SurvivalAzazelBehaviour enemy,
        CutsceneCharacterLoader cutscene, Transform parent)
    {
        if (enemy && bodies.TryGetValue(key, out var prior) && prior.SameGrab(enemy, model)) return;
        Remove(key);
        if (model != null) bodies[key] = new Body(model, enemy, cutscene, parent);
    }

    private static void Remove(int key)
    {
        if (bodies.Remove(key, out var body)) body.Dispose();
    }

    public static void Animate()
    {
        if (bodies.Count == 0) return;
        foreach (var (key, body) in bodies.ToArray())
        {
            try { if (body.Update()) continue; }
            catch (Exception e) { Warn("animate", e); }
            Remove(key);
        }
    }

    public static void Clear()
    {
        choices.Clear();
        foreach (var body in bodies.Values) body.Dispose();
        bodies.Clear();
        warned = false;
    }

    public static void Uninstall()
    {
        Clear();
        Hooks.UnpatchSelf();
    }

    private sealed class Body(Entry model, SurvivalAzazelBehaviour enemy,
        CutsceneCharacterLoader cutscene, Transform parent) : IDisposable
    {
        private readonly Task<Model> load = Task.Run(model.Load);
        private readonly float deadline = Time.unscaledTime + 15;
        private float retry;
        private AvatarView view;
        private ModelAssets assets;
        private Animator rig;
        private SkinnedMeshRenderer[] skins;

        public bool SameGrab(SurvivalAzazelBehaviour owner, Entry entry) =>
            enemy == owner && entry == model && (!rig || (enemy.knockoutRagdoll && enemy.knockoutRagdoll.animator == rig));

        public bool Update()
        {
            if (!enemy && !cutscene) return false;
            if (view == null)
            {
                if (Time.unscaledTime > deadline)
                {
                    Plugin.Logger.LogWarning("[Body] Timed out waiting for humanoid and outfit.");
                    return false;
                }
                if (!load.IsCompleted || Time.unscaledTime < retry) return true;
                retry = Time.unscaledTime + .1f;
                if (enemy)
                {
                    var doll = enemy.knockoutRagdoll;
                    if (!doll || !doll.gameObject.activeInHierarchy || doll.renderers == null) return true;
                    rig = doll.animator;
                    skins = doll.renderers.ToArray();
                }
                else
                {
                    var root = parent ? parent : cutscene.transform;
                    rig = root.GetComponentInParent<Animator>();
                    if (!rig) rig = root.GetComponentInChildren<Animator>();
                    if (!rig) rig = cutscene.GetComponentInParent<Animator>();
                    if (!rig || rig.GetComponentInParent<CharacterLoader>()) return true;
                    skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                        .Where(x => x && x.GetComponentInParent<Animator>() == rig).ToArray();
                }
                if (!rig || !rig.avatar || !rig.isHuman || !skins.Any(x => x && x.sharedMesh &&
                    x.enabled && x.gameObject.activeInHierarchy)) return true;
                assets = new ModelAssets(load.GetAwaiter().GetResult());
                view = new AvatarView(rig, skins, assets, sceneBody: true);
            }
            if (!rig || !rig.gameObject.activeInHierarchy) return false;
            if (enemy && (!enemy.knockoutRagdoll || enemy.knockoutRagdoll.animator != rig)) return false;
            view.Animate(skins.Any(x => x && x.enabled && x.gameObject.activeInHierarchy));
            return true;
        }

        public void Dispose()
        {
            if (assets == null)
                _ = load.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            view?.Dispose();
            assets?.Dispose();
        }
    }
}

