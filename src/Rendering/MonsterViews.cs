// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// Some actors have more than one skeleton below a single Animator.
internal readonly record struct HumanoidRig(Transform Root, Transform Hip);

internal sealed class MonsterViews : IDisposable
{
    private readonly MonsterPolicy policy = new();
    private readonly Dictionary<Entry, Group> groups = new();
    private readonly HashSet<Entry> used = new();
    private readonly HashSet<Target> present = new();
    private Catalog models;
    private MonsterOutfits choice;
    internal MonsterOutfits Advertised { get; private set; }
    private Survival survival;
    private SceneRoots roots;
    private float nextScan;
    private bool failed;
    public bool Guest => policy.Guest;
    public bool Personal => policy.Personal;

    public void Toggle()
    {
        if (!Guest) return;
        policy.Toggle();
        nextScan = 0;
    }

    public void Update(Catalog catalog, MonsterOutfits host)
    {
        try
        {
            // Poll only the director references between scans. A newly spawned
            // intro actor must not wait for another world-wide object search.
            if (Time.unscaledTime < nextScan && !groups.Values.Any(g => g.LoadCompleted) &&
                (!survival || SceneRoots.Read(survival) == roots)) return;
            nextScan = Time.unscaledTime + .75f;
            bool running = BoltNetwork.IsRunning;
            bool guest = running && !BoltNetwork.IsSinglePlayer && !BoltNetwork.IsServer;
            nint server = guest ? BoltNetwork.Server?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
            var menu = running ? Object.FindObjectOfType<SurvivalLobbyController>() : null;
            bool lobby = menu && menu.m_SurvivalPlayer;
            var match = running && !lobby ? Object.FindObjectOfType<Survival>() : null;
            policy.Observe(server, match, lobby);
            if (!match || (guest && server == 0))
            {
                Dispose();
                return;
            }
            choice = policy.Choose(Plugin.Monsters, host);
            models = catalog;
            used.Clear();
            present.Clear();
            survival = match;
            foreach (var boss in Object.FindObjectsOfType<SurvivalAzazelBehaviour>())
            {
                if (!boss || !boss.animator || !boss.animator.avatar) continue;
                var slot = boss.GetComponent<AzazelZaraBehaviour>() ? Target.Zara :
                    MonsterSceneRole.Slot(boss.animator.avatar.name) ?? Target.Boss;
                Select(slot)?.TrackBoss(boss);
            }
            foreach (var demon in Object.FindObjectsOfType<SurvivalDemonBehaviour>())
            {
                if (!demon || !demon.animator || !demon.animator.avatar || !demon.animator.avatar.isHuman) continue;
                var slot = MonsterSceneRole.Slot(demon.animator.avatar.name) ?? Target.Demon;
                Select(slot)?.Track(demon, demon.animator, demon.bodyRenderers, demon.eyesRenderers,
                    [demon.horn1Renderer, demon.horn2Renderer]);
            }
            foreach (var ghost in Object.FindObjectsOfType<PurgatoryGhostBehaviour>())
                if (ghost && ghost.m_Animator && ghost.m_Animator.avatar && ghost.m_Animator.avatar.isHuman)
                    Select(Target.Ghost)?.Watch(ghost.m_Animator);
            foreach (var doll in Object.FindObjectsOfType<DollBehaviour>())
                if (doll && doll.animator && doll.animator.avatar && doll.animator.avatar.isHuman)
                    Select(Target.Doll)?.Track(doll, doll.animator, doll.BodyRenderers, doll.HeadRenderers,
                        doll.EyeRenderers?.Select(x => (Renderer)x).ToArray());
            foreach (var head in DollHeadView.Roots())
                Select(Target.Doll)?.TrackHead(head);
            foreach (var bone in Object.FindObjectsOfType<CorpseBehaviour>())
                if (bone) TrackCorpse(bone.m_Animator);
            foreach (var bone in Object.FindObjectsOfType<PurgatoryCorpseBehaviour>())
                if (bone) TrackCorpse(bone.m_Animator);
            // Basic enemy controllers also include the Town ghosts. Only their own humanoid rigs qualify.
            foreach (var enemy in Object.FindObjectsOfType<EntityEventListener<IEnemyBasicState>>())
            {
                if (!enemy) continue;
                foreach (var rig in enemy.gameObject.GetComponentsInChildren<Animator>(true))
                {
                    if (!rig || !rig.avatar || !rig.avatar.isHuman ||
                        rig.GetComponentInParent<CharacterLoader>(true) || rig.GetComponentInParent<CutsceneCharacterLoader>(true) ||
                        rig.GetComponentInParent<BoltEntity>(true) != enemy.entity) continue;
                    var slot = MonsterSceneRole.Slot(rig.avatar.name) ?? Target.Demon;
                    if (!MonsterOutfits.IsBoss(slot)) Select(slot)?.Watch(rig);
                }
            }
            try
            {
                roots = SceneRoots.Read(match);
                TrackScenes(match);
                failed = false;
            }
            catch (Exception e)
            {
                if (!failed) Plugin.Logger.LogWarning("[Monster] Scene scan failed: " + e.GetType().Name);
                failed = true;
            }
            Advertised = guest ? default : choice.ForScene(present);
            foreach (var (entry, group) in groups)
            {
                group.Sweep();
                if (used.Contains(entry) || group.HasBody && group.StillSelected(models, choice)) continue;
                group.Dispose();
                groups.Remove(entry);
            }
        }
        catch (Exception e)
        {
            Dispose();
            if (!failed) Plugin.Logger.LogWarning("[Monster] Scan failed: " + e.GetType().Name);
            failed = true;
            nextScan = Time.unscaledTime + 5;
        }
    }

    private void TrackCorpse(Animator rig)
    {
        if (rig && rig.avatar && rig.avatar.name == "CorpseAvatar") Select(Target.Corpse)?.Watch(rig);
    }

    private Group Select(Target slot)
    {
        present.Add(slot);
        var entry = models.Find(choice.Resolve(slot));
        if (entry == null) return null;
        if (!groups.TryGetValue(entry, out var group)) groups[entry] = group = new Group(entry.ModelId);
        if (used.Add(entry)) group.Set(entry);
        group.Slots.Add(slot);
        return group.Ready ? group : null;
    }

    private readonly record struct SceneRoots(GameObject Ending, bool Playing, GameObject Anna,
        GameObject Molly, GameObject Inmate, GameObject Ghost, GameObject Nathan, GameObject April, GameObject Kai)
    {
        public static SceneRoots Read(Survival match)
        {
            if (match.m_endingPlaying) return new(match.m_activeEnding, true, null, null, null, null, null, null, null);
            var farm = match.m_AnnaIntro;
            var asylum = match.m_MollyIntro;
            var town = match.m_TownIntro;
            var slaughterhouse = match.m_SlaughterhouseIntro;
            var manor = match.m_ManorIntro;
            var carnival = match.m_CarnivalIntro;
            return new(match.m_activeEnding, false, farm ? farm.introAnna : null,
                asylum ? asylum.m_Molly : null, asylum ? asylum.m_Inmate : null,
                town ? town.m_SaloonGhost : null, slaughterhouse ? slaughterhouse.m_IntroNathan : null,
                manor ? manor.m_IntroApril : null, carnival ? carnival.m_IntroKai : null);
        }
    }

    private void TrackScenes(Survival match)
    {
        // Directors own independent actors, often without a Bolt entity or AI.
        TrackRoot(roots.Ending);
        if (roots.Playing) return;
        TrackScares(match.azazelJumpScares);
        TrackScares(match.crawlerJumpScares);
        TrackScares(match.hidingJumpScares);
        TrackRoot(roots.Anna);
        TrackRoot(roots.Molly);
        TrackRoot(roots.Inmate);
        TrackRoot(roots.Ghost);
        TrackRoot(roots.Nathan);
        TrackRoot(roots.April);
        TrackRoot(roots.Kai);
    }

    private void TrackScares(IEnumerable<JumpScare> shots)
    {
        if (shots == null) return;
        foreach (var shot in shots)
            if (shot) TrackRoot(shot.gameObject);
    }

    private void TrackRoot(GameObject root)
    {
        if (!root) return;
        foreach (var rig in root.GetComponentsInChildren<Animator>(true))
        {
            if (!rig || !rig.avatar) continue;
            var role = MonsterSceneRole.Identify(rig.avatar.name, rig.avatar.isHuman);
            if (role == MonsterRole.None || rig.GetComponentInParent<CharacterLoader>(true) ||
                rig.GetComponentInParent<CutsceneCharacterLoader>(true)) continue;
            Select(MonsterSceneRole.Slot(rig.avatar.name).Value)?.Watch(rig);
        }
    }

    public void Animate()
    {
        foreach (var group in groups.Values) group.Animate();
    }

    public void Dispose()
    {
        survival = null;
        roots = default;
        foreach (var group in groups.Values) group.Dispose();
        groups.Clear();
        used.Clear();
        present.Clear();
        models = null;
        choice = Advertised = default;
    }

    // One asset set per selected model. Each live animator has independent pose handles.
    private sealed class Group(string kind) : IDisposable
    {
        private readonly Dictionary<int, Binding> bindings = new();
        private readonly Dictionary<int, Animator> waiting = new();
        private readonly HashSet<int> seen = new();
        private readonly Dictionary<int, BindingRetry> retries = new();
        private BindingRetry loadRetry;
        private Entry entry;
        private Task<(Model Data, bool[][] Masks)> pending;
        private bool[][] masks;
        private readonly Dictionary<int, DollHeadView> heads = new();
        private ModelAssets assets;
        public readonly HashSet<Target> Slots = new();
        public bool HasBody => bindings.Count > 0;
        public bool StillSelected(Catalog catalog, MonsterOutfits current) =>
            Slots.Any(slot => catalog.Find(current.Resolve(slot)) == entry);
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

        private bool NeedsBinding(Animator rig, out int key, HumanoidRig? skeleton = null, GameObject form = null)
        {
            key = rig.GetInstanceID();
            if (!seen.Add(key)) return false;
            if (bindings.TryGetValue(key, out var current))
            {
                if (current.Rig == rig && current.Avatar == rig.avatar && current.Skeleton == skeleton &&
                    current.Form == form && current.Parts.Any(x => x)) return false;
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

        public void TrackBoss(SurvivalAzazelBehaviour boss)
        {
            var zara = boss.GetComponent<AzazelZaraBehaviour>();
            var rig = boss.animator;
            if (!zara)
            {
                Track(boss, rig, boss.bodyRenderers, boss.eyesRenderers);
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
            Track(boss, rig, form.GetComponentsInChildren<SkinnedMeshRenderer>(true), null, hats, skeleton, form);
        }

        public void Track(Behaviour enemy, Animator rig, IEnumerable<SkinnedMeshRenderer> body,
            IEnumerable<SkinnedMeshRenderer> eyes, Renderer[] extras = null, HumanoidRig? skeleton = null, GameObject form = null)
        {
            if (!rig || !rig.avatar || !rig.avatar.isHuman || body == null) return;
            // A physics handoff can disable both components without removing the skeleton.
            if (!NeedsBinding(rig, out int key, skeleton, form) || Waiting(key)) return;
            if (rig.isActiveAndEnabled && !rig.isInitialized) return;
            try
            {
                var parts = body.Where(x => x && x.sharedMesh).ToArray();
                if (parts.Length == 0) return;
                var skins = parts.Concat(eyes ?? Array.Empty<SkinnedMeshRenderer>()).Distinct().ToArray();
                var view = new AvatarView(rig, skins, assets, sceneBody: true, accessories: extras,
                    monsterParts: parts, skeleton: skeleton, doll: enemy as DollBehaviour);
                bindings.Add(key, new(rig, rig.avatar, parts, view, enemy, skins, extras, skeleton, form));
            }
            catch (Exception e) { Retry(key, e); }
        }

        private bool Waiting(int key) => retries.TryGetValue(key, out var retry) && retry.Waiting;

        private void Retry(int key, Exception e)
        {
            if (!retries.TryGetValue(key, out var retry)) retries[key] = retry = new();
            retry.Fail($"[Monster] {kind} binding failed", e);
        }

        public void Sweep()
        {
            foreach (var key in retries.Keys.Where(x => !seen.Contains(x)).ToArray())
                retries.Remove(key);
            foreach (var key in waiting.Keys.Where(x => !seen.Contains(x) || bindings.ContainsKey(x)).ToArray())
                waiting.Remove(key);
            foreach (var key in bindings.Keys.Where(x => !seen.Contains(x)).ToArray())
            {
                var item = bindings[key];
                if (item.Live && !item.Enemy && item.VisibleBody && item.SourceActive) continue;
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
                }
                catch (Exception e) { Retry(key, e); }
            }
            foreach (var (key, item) in bindings)
            {
                try
                {
                    var body = item.VisibleBody;
                    if (body && item.Live) item.FollowBody(body, assets);
                    bool show = body && item.SourceActive;
                    item.Animate(show);
                    if (show) retries.Remove(key);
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
            Slots.Clear();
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

        private sealed class Binding(Animator rig, Avatar avatar, SkinnedMeshRenderer[] parts,
            AvatarView view, Behaviour enemy = null, SkinnedMeshRenderer[] skins = null, Renderer[] extras = null,
            HumanoidRig? skeleton = null, GameObject form = null) : IDisposable
        {
            public readonly Animator Rig = rig;
            public readonly Avatar Avatar = avatar;
            public readonly SkinnedMeshRenderer[] Parts = parts;
            public readonly Behaviour Enemy = enemy;
            public readonly HumanoidRig? Skeleton = skeleton;
            public readonly GameObject Form = form;
            public AvatarView View = view;
            private Animator source = rig;
            public bool Live => skins != null;
            public bool SourceActive => source && source.gameObject.activeInHierarchy &&
                (Form is null || (Form && Form.activeInHierarchy && Skeleton is { } selected &&
                    selected.Root && selected.Hip && selected.Hip.gameObject.activeInHierarchy));
            public SkinnedMeshRenderer VisibleBody => Rig && Rig.avatar == Avatar
                ? Parts.FirstOrDefault(x => x && x.enabled && x.gameObject.activeInHierarchy) : null;

            private AnimatorCullingMode? savedCulling;

            public void Animate(bool show)
            {
                // Suppressing the native meshes must not stop bone updates. Release
                // the override when physics takes over, but keep sampling its pose.
                if (show && source == Rig && Rig.isActiveAndEnabled)
                {
                    var mode = Rig.cullingMode;
                    if (mode != AnimatorCullingMode.AlwaysAnimate)
                    {
                        savedCulling = mode;
                        Rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    }
                }
                else RestoreCulling();
                View.Animate(show);
            }

            private void RestoreCulling()
            {
                if (savedCulling is not { } mode) return;
                if (Rig && Rig.cullingMode == AnimatorCullingMode.AlwaysAnimate)
                    Rig.cullingMode = mode;
                savedCulling = null;
            }

            public void Dispose()
            {
                RestoreCulling();
                View.Dispose();
            }

            public void FollowBody(SkinnedMeshRenderer body, ModelAssets assets)
            {
                // PoseHandle reads transforms directly, including physics on the original bones.
                // Only switch roots for a separate skeleton driving the visible skin.
                if (Enemy is not SurvivalDemonBehaviour demon || !demon) return;
                var bone = body.rootBone;
                var next = Rig;
                if (bone)
                {
                    var candidate = bone.GetComponentInParent<Animator>(true);
                    // A settled corpse can become kinematic again without changing skins.
                    if (candidate && candidate == source) return;
                    if (candidate && candidate != Rig && candidate.avatar && candidate.avatar.isHuman &&
                        !candidate.GetComponentInParent<CharacterLoader>(true) &&
                        !candidate.GetComponentInParent<CutsceneCharacterLoader>(true) &&
                        demon.rigRigidbodies is { } bodies && bodies.Any(rb => rb && !rb.isKinematic &&
                            rb.gameObject.activeInHierarchy && rb.transform.IsChildOf(candidate.transform)))
                        next = candidate;
                }
                if (next == source) return;
                var replacement = new AvatarView(next, skins, assets, sceneBody: true, accessories: extras, monsterParts: Parts);
                View.Dispose();
                View = replacement;
                source = next;
            }
        }
    }
}
