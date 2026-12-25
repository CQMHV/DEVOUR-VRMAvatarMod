// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// Some actors have more than one skeleton below a single Animator.
internal readonly record struct HumanoidRig(Transform Root, Transform Hip)
{
    // InmateLPAvatar encodes Armature/Hips relative to Rig, below the prefab Animator.
    internal static HumanoidRig Inmate(Transform hip, out float scale)
    {
        if (!hip || !hip.parent || !hip.parent.parent || hip.parent.parent.Find("Armature/Hips") != hip)
            throw new InvalidDataException("Missing inmate Armature/Hips.");
        // Rig is inherited by the VRM. Only Armature's vertical scale remains to apply.
        scale = hip.parent.localScale.y;
        if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid inmate armature scale.");
        return new(hip.parent.parent, hip);
    }

    internal static void AlignSeat(Transform anchor, Transform sourceHip, Transform targetHip) =>
        anchor.position += sourceHip.position - targetHip.position;
}

internal sealed class MonsterViews : IDisposable
{
    private readonly MonsterPolicy policy = new();
    private readonly Dictionary<Entry, MonsterGroup> groups = new();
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
            bool bosses = choice.Uses(Target.Boss);
            bool minions = choice.Uses(Target.Demon);
            bool dolls = !string.IsNullOrEmpty(choice.Resolve(Target.Doll));
            if (bosses)
            {
                foreach (var boss in Object.FindObjectsOfType<SurvivalAzazelBehaviour>())
                {
                    if (!boss || !boss.animator || !boss.animator.avatar) continue;
                    var slot = boss.GetComponent<AzazelZaraBehaviour>() ? Target.Zara :
                        MonsterSceneRole.Slot(boss.animator.avatar.name) ?? Target.Boss;
                    Select(slot)?.TrackBoss(slot, boss);
                }
            }
            if (minions)
            {
                foreach (var demon in Object.FindObjectsOfType<SurvivalDemonBehaviour>())
                {
                    if (!demon || !demon.animator || !demon.animator.avatar || !demon.animator.avatar.isHuman) continue;
                    var slot = MonsterSceneRole.Slot(demon.animator.avatar.name) ?? Target.Demon;
                    Select(slot)?.Track(slot, demon, demon.animator, demon.bodyRenderers, demon.eyesRenderers,
                        [demon.horn1Renderer, demon.horn2Renderer]);
                }
                foreach (var ghost in Object.FindObjectsOfType<PurgatoryGhostBehaviour>())
                    if (ghost && ghost.m_Animator && ghost.m_Animator.avatar && ghost.m_Animator.avatar.isHuman)
                        Select(Target.Ghost)?.Watch(ghost.m_Animator);
                foreach (var bone in Object.FindObjectsOfType<CorpseBehaviour>())
                    if (bone) TrackCorpse(bone.m_Animator);
                foreach (var bone in Object.FindObjectsOfType<PurgatoryCorpseBehaviour>())
                    if (bone) TrackCorpse(bone.m_Animator);
            }
            if (minions || dolls)
            {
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
            }
            if (dolls)
            {
                foreach (var doll in Object.FindObjectsOfType<DollBehaviour>())
                    if (doll && doll.animator && doll.animator.avatar && doll.animator.avatar.isHuman)
                        Select(Target.Doll)?.Track(Target.Doll, doll, doll.animator, doll.BodyRenderers, doll.HeadRenderers,
                            doll.EyeRenderers?.Select(x => (Renderer)x).ToArray());
                foreach (var head in DollHeadView.Roots())
                    Select(Target.Doll)?.TrackHead(head);
            }
            try
            {
                roots = SceneRoots.Read(match);
                if (bosses || minions || dolls) TrackScenes(match);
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
                group.Sweep(models, choice);
                if (used.Contains(entry) || group.HasBody) continue;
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

    private MonsterGroup Select(Target slot)
    {
        present.Add(slot);
        var entry = models.Find(choice.Resolve(slot));
        if (entry == null) return null;
        if (!groups.TryGetValue(entry, out var group)) groups[entry] = group = new MonsterGroup(entry.ModelId);
        if (used.Add(entry)) group.Set(entry);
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
}
