// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using HarmonyLib;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Devour.VRMAvatarMod.Rendering;

// These bodies have their own animators and no network entity of their own.
internal static class SceneBodies
{
    private static readonly Harmony Hooks = new(ModInfo.Id + ".bodies");
    private static readonly Dictionary<int, Body> bodies = new();
    private static readonly Dictionary<int, Selection> choices = new();
    private sealed record Selection(nint State, int Connection, string PlayerId, Entry Model);
    private static int scene;
    private static Survival survival;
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
            catch (Exception e) { Plugin.Logger.LogWarning($"[Body] {type.Name}.{method} unavailable: {e.GetType().Name}"); }
        }

        // These maps declare their own pickup handlers. A derived handler can
        // invoke the base handler too, so Grab is idempotent per carrier/victim.
        foreach (var type in new[] { typeof(SurvivalAzazelBehaviour), typeof(AzazelZaraBehaviour),
            typeof(AzazelSamBehaviour), typeof(AzazelNathanBehaviour), typeof(AzazelAprilBehaviour),
            typeof(AzazelKaiBehaviour) })
        {
            After(type, "OnPlayerPickedUpEvent", nameof(Capture));
            After(type, "OnKnockoutEvent", nameof(Knockout));
        }
        After(typeof(SurvivalAzazelBehaviour), "OnKnockoutGrabRagdollEvent", nameof(Grab));
        After(typeof(SurvivalAzazelBehaviour), "KnockoutSwitchRenderersBack", nameof(Released));
        After(typeof(AzazelSamBehaviour), "OnKnockoutBreakNeck", nameof(Execution));
        After(typeof(AzazelNathanBehaviour), "BloodSpurt", nameof(Execution));
        After(typeof(AzazelKaiBehaviour), "OnKaiKnockoutHit", nameof(Execution));
        After(typeof(CutsceneCharacterLoader), "LoadOutfit", nameof(Cutscene));
    }

    private static void CheckScene()
    {
        int current = SceneManager.GetActiveScene().handle;
        if (scene == current) return;
        Clear();
        scene = current;
    }

    public static void Remember(CharacterLoader player, Entry model)
    {
        if (!player) return;
        try
        {
            CheckScene();
            if (!player.entity || !player.entity.IsAttached || player.state is not { } state) return;
            // The director can outlive the Bolt entity. Keep identity and outfit,
            // not a reference to the destroyed scene object.
            int key = player.GetInstanceID();
            var selection = new Selection(state.Pointer, state.ConnectionId, state.PlayerId, model);
            foreach (var (other, prior) in choices)
                if (other != key && (prior.State == selection.State ||
                    (!string.IsNullOrEmpty(selection.PlayerId) && prior.PlayerId == selection.PlayerId)))
                    choices.Remove(other);
            choices[key] = selection;
        }
        catch (Exception e)
        {
            if (!warned) Warn("track", e);
            warned = true;
        }
    }

    private static void Warn(string action, Exception e) =>
        Plugin.Logger.LogWarning($"[Body] {action}: {e.GetType().Name}");

    private static void Capture(SurvivalAzazelBehaviour __instance, BoltEntity __0, BoltEntity __1)
    {
        try
        {
            if (__instance && __0 && __instance.entity == __0) Grab(__instance, __1);
        }
        catch (Exception e) { Warn("capture", e); }
    }

    private static void Knockout(SurvivalAzazelBehaviour __instance, BoltEntity __0, BoltEntity __1)
    {
        Capture(__instance, __0, __1);
        if (!__instance || !__0 || __instance.entity != __0 || !__1) return;
        // These executions have a distinct impact cue after the knockout starts.
        if (__instance.GetComponent<AzazelSamBehaviour>() || __instance.GetComponent<AzazelNathanBehaviour>() ||
            __instance.GetComponent<AzazelKaiBehaviour>()) return;
        if (bodies.TryGetValue(__instance.GetInstanceID(), out var body) && body.SameGrab(__instance, __1))
            body.Executed = true;
    }

    private static void Execution(SurvivalAzazelBehaviour __instance)
    {
        if (__instance && bodies.TryGetValue(__instance.GetInstanceID(), out var body))
            body.Executed = true;
    }

    private static void Grab(SurvivalAzazelBehaviour __instance, BoltEntity __0)
    {
        try
        {
            if (!__instance || !__0) return;
            CheckScene();
            int key = __instance.GetInstanceID();
            if (bodies.TryGetValue(key, out var prior) && prior.SameGrab(__instance, __0)) return;
            Remove(key);
            bodies[key] = new Body(null, __instance, __0, null, null);
        }
        catch (Exception e) { Warn("grab", e); }
    }

    private static void Released(SurvivalAzazelBehaviour __instance, BoltEntity __0)
    {
        try
        {
            if (!__instance) return;
            int key = __instance.GetInstanceID();
            if (bodies.TryGetValue(key, out var body) && body.SameGrab(__instance, __0)) Remove(key);
        }
        catch (Exception e) { Warn("release", e); }
    }

    private static void Cutscene(CutsceneCharacterLoader __instance, IPlayerState __1, Transform __2)
    {
        try
        {
            if (!__instance || __1 == null) return;
            CheckScene();
            if (!survival) survival = UnityEngine.Object.FindObjectOfType<Survival>();
            string id = __1.PlayerId;
            var candidates = choices.Values.Where(x => string.IsNullOrEmpty(id) ||
                string.IsNullOrEmpty(x.PlayerId) || x.PlayerId == id).ToArray();
            int match = BodyIdentity.Match(candidates.Select(x => (x.State, x.Connection)).ToArray(),
                __1.Pointer, __1.ConnectionId);
            int key = __instance.GetInstanceID();
            Remove(key);
            if (match >= 0 && candidates[match].Model is { } model)
                bodies[key] = new Body(model, null, null, __instance, __2);
        }
        catch (Exception e) { Warn("cutscene", e); }
    }

    private static void Remove(int key)
    {
        if (bodies.Remove(key, out var body)) body.Dispose();
    }

    // A carried player can be rendered by a different rig than the network character.
    internal static KnockoutRagdoll CarriedBody(CharacterLoader local)
    {
        if (local && local.entity && local.entity.IsAttached)
            foreach (var body in bodies.Values)
                if (body.ForVictim(local.entity) is { } doll && doll && doll.gameObject.activeInHierarchy)
                    return doll;
        return null;
    }

    private static readonly List<KeyValuePair<int, Body>> activeBodies = new();

    public static void Animate()
    {
        if (bodies.Count == 0) return;
        CheckScene();
        activeBodies.AddRange(bodies);
        foreach (var (key, body) in activeBodies)
        {
            try { if (body.Update()) continue; }
            catch (Exception e) { Warn("animate", e); }
            Remove(key);
        }
        activeBodies.Clear();
    }

    public static void Clear()
    {
        survival = null;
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

    private sealed class Body(Entry model, SurvivalAzazelBehaviour enemy, BoltEntity victim,
        CutsceneCharacterLoader cutscene, Transform parent) : IDisposable
    {
        private Task<Model> load = model == null ? null : Task.Run(model.Load);
        private float deadline = Time.unscaledTime + 15;
        private BindingRetry failure;
        public bool Executed;
        private CharacterLoader speaker;
        private KnockoutRagdoll doll;
        private Avatar avatar;
        private float retry;
        private AvatarView view;
        private ModelAssets assets;
        private Animator rig;
        private SkinnedMeshRenderer[] skins;

        public KnockoutRagdoll ForVictim(BoltEntity local) =>
            victim == local && enemy ? (enemy.knockoutRagdoll ? enemy.knockoutRagdoll : doll) : null;

        public bool SameGrab(SurvivalAzazelBehaviour owner, BoltEntity player) =>
            enemy == owner && victim == player;

        private bool UpdateGrab()
        {
            if (!enemy || !victim || !victim.IsAttached) return false;
            if (Time.unscaledTime > deadline && view == null) return false;
            if (failure?.Waiting == true && load == null) return true;
            // The pickup event can precede the next multiplayer roster update.
            if (load == null)
            {
                var player = victim.GetComponent<CharacterLoader>();
                if (!player || !choices.TryGetValue(player.GetInstanceID(), out var choice) ||
                    player.state is not { } state || choice.State != state.Pointer ||
                    choice.Connection != state.ConnectionId || choice.PlayerId != state.PlayerId ||
                    choice.Model == null) return true;
                speaker = player;
                load = Task.Run(choice.Model.Load);
            }
            if (!load.IsCompleted) return true;
            var current = enemy.knockoutRagdoll;
            // A controller handoff may clear the reference for a frame before
            // the outgoing body actually leaves the shot. Never prolong its lease.
            bool handingOff = !current;
            if (handingOff && view != null && doll && Time.unscaledTime <= deadline) current = doll;
            var next = current ? current.animator : null;
            var renderers = current ? current.renderers : null;
            if (!current || !current.gameObject.activeInHierarchy || !next || !next.gameObject.activeInHierarchy ||
                !next.avatar || !next.avatar.isHuman || renderers == null || renderers.Length == 0)
            {
                view?.Hide();
                return Time.unscaledTime <= deadline;
            }

            bool changed = doll != current || rig != next || avatar != next.avatar || skins?.Length != renderers.Length;
            bool visible = false;
            for (int i = 0; i < renderers.Length; ++i)
            {
                var part = renderers[i];
                if (!changed && skins[i] != part) changed = true;
                if (part && part.sharedMesh && part.enabled && part.gameObject.activeInHierarchy) visible = true;
            }
            if (changed)
            {
                view?.Dispose();
                view = null;
                doll = current;
                rig = next;
                avatar = next.avatar;
                skins = renderers.ToArray();
                failure = null;
            }
            if (!visible)
            {
                view?.Hide();
                return Time.unscaledTime <= deadline;
            }
            if (failure?.Waiting == true) return true;
            if (view == null && rig.isActiveAndEnabled && !rig.isInitialized) return true;
            try
            {
                assets ??= new ModelAssets(load.GetAwaiter().GetResult());
                view ??= new AvatarView(rig, skins, assets, sceneBody: true);
                view.Animate(true, grabbed: true,
                    expression: Executed ? PlayerFace.Closed : PlayerFace.Frightened, speaker: speaker);
                failure = null;
                if (!handingOff) deadline = Time.unscaledTime + 15;
            }
            catch (Exception e)
            {
                view?.Dispose();
                view = null;
                if (load.IsFaulted || load.IsCanceled) load = null;
                (failure ??= new()).Fail("[Body] Grab binding failed", e);
            }
            return true;
        }

        public bool Update()
        {
            if (enemy is not null) return UpdateGrab();
            if (!cutscene) return false;
            if (view == null)
            {
                if (!load.IsCompleted || Time.unscaledTime < retry) return true;
                retry = Time.unscaledTime + .1f;
                var root = parent ? parent : cutscene.transform;
                rig = root.GetComponentInParent<Animator>();
                if (!rig) rig = root.GetComponentInChildren<Animator>();
                if (!rig) rig = cutscene.GetComponentInParent<Animator>();
                if (!rig || rig.GetComponentInParent<CharacterLoader>()) return true;
                skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(x => x && x.GetComponentInParent<Animator>() == rig).ToArray();
                if (!rig.avatar || !rig.isHuman || !rig.isInitialized ||
                    !skins.Any(x => x && x.sharedMesh &&
                    x.enabled && x.gameObject.activeInHierarchy)) return true;
                assets = new ModelAssets(load.GetAwaiter().GetResult());
                view = new AvatarView(rig, skins, assets, sceneBody: true);
            }
            if (!rig) return false;
            if (!rig.gameObject.activeInHierarchy)
            {
                view.Hide();
                return true;
            }
            bool defeat = survival && survival.m_endingPlaying &&
                ViewContext.Resolve(null, survival, null).Kind == ShotKind.Defeat;
            view.Animate(skins.Any(x => x && x.enabled && x.gameObject.activeInHierarchy),
                expression: defeat ? PlayerFace.Closed : PlayerFace.Normal);
            return true;
        }

        public void Dispose()
        {
            if (assets == null && load != null)
                _ = load.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            view?.Dispose();
            assets?.Dispose();
        }
    }
}

