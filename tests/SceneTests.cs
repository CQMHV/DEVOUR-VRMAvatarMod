// SPDX-License-Identifier: AGPL-3.0-only
using System.Reflection;
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using Devour.VRMAvatarMod.Rendering;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.SceneManagement;
using World = UnityEngine.Object;

internal static class SceneTests
{
    private static void Hook(string method, params object[] args) =>
        typeof(SceneBodies).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);

    private static int BodyCount => ((System.Collections.IDictionary)typeof(SceneBodies)
        .GetField("bodies", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count;

    private static void InmateRigTests(Action<bool, string> check)
    {
        var rig = new Transform { parent = new Transform(), localScale = new(1.2f, 1.2f, 1.2f) };
        var armature = new Transform { parent = rig, localScale = new(.425f, .425f, .486f) };
        var hip = new Transform { parent = armature, localPosition = new(0, 1, 2) };
        rig.Children.Add("Armature/Hips", hip);
        var skeleton = HumanoidRig.Inmate(hip, out float scale);
        check(skeleton.Root == rig && skeleton.Hip == hip, "inmate reads pose relative to Rig");
        check(MathF.Abs(scale * skeleton.Root.localScale.y - .51f) < .0001f, "inmate inherits Rig scale once");
        var anchor = new Transform { parent = rig };
        var target = new Transform { parent = anchor, localPosition = new(1, 2, 3) };
        HumanoidRig.AlignSeat(anchor, hip, target);
        HumanoidRig.AlignSeat(anchor, hip, target);
        check(target.position == hip.position, "inmate stays seated without cumulative offset");
        hip.localPosition = new(2, 3, 4);
        HumanoidRig.AlignSeat(anchor, hip, target);
        check(target.position == hip.position, "inmate follows moving seat");
        armature.localScale = default;
        try { HumanoidRig.Inmate(hip, out _); check(false, "zero inmate scale accepted"); }
        catch (InvalidDataException) { check(true, "zero inmate scale rejected"); }
        rig.Children.Clear();
        armature.localScale = new(1, 1, 1);
        try { HumanoidRig.Inmate(hip, out _); check(false, "missing inmate path accepted"); }
        catch (InvalidDataException) { check(true, "missing inmate path rejected"); }
    }

    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        InmateRigTests(check);
        DissolveTests.Run(check);
        var errors = new List<string>();
        void Expect(bool ok, string name)
        {
            if (!ok) errors.Add(name);
            else check(true, name);
        }
        // Advance game time explicitly. Only the fixture's asynchronous disk read uses wall time.
        void Until(Func<bool> done, Action tick)
        {
            if (!SpinWait.SpinUntil(() => { tick(); return done(); }, 3000))
                throw new TimeoutException("Scene fixture did not load");
        }
        var local = new CharacterLoader();
        var remote = new CharacterLoader();
        World.World.Add(remote);
        remote.animator.Failures = 2;
        using var peers = new RemotePlayers();
        void Poll() { peers.Tick(catalog, "studio.test", local, default); peers.Animate(); }
        Until(() => remote.animator.Attempts > 0, Poll);
        Poll();
        Expect(remote.animator.Attempts == 1, "peer retry is throttled");
        Time.unscaledTime += .3f;
        Poll();
        Time.unscaledTime += .3f;
        Poll();
        Expect(remote.animator.Attempts == 2 && !remote.animator.Visible, "second failure increases retry delay");
        Time.unscaledTime += .3f;
        Poll();
        Expect(remote.animator.Visible && remote.animator.Attempts == 3, "same peer recovers");
        int created = ModelAssets.Created;
        remote.hasLoadedOutfit = false;
        Time.unscaledTime += 1;
        Poll();
        Expect(remote.animator.Visible, "lobby outfit refresh preserves confirmed rig");
        remote.skinnedMeshRenderers[0].enabled = false;
        Poll();
        Expect(!remote.animator.Visible, "hidden player stays hidden during refresh");
        remote.skinnedMeshRenderers[0].enabled = true;
        remote.hasLoadedOutfit = true;
        Poll();
        Expect(remote.animator.Visible && remote.animator.Attempts == 3, "outfit returns without loading or rebinding");
        var previousRig = remote.animator;
        remote.animator = new Animator();
        Poll();
        Expect(!previousRig.Visible && remote.animator.Visible, "new lobby rig bound on first ready frame");
        World.World.Remove(remote);
        SceneManager.Handle++;
        Poll();
        Expect(!remote.animator.Visible, "scene transition releases old renderer");
        Time.unscaledTime += 120;
        Poll();
        World.World.Add(remote);
        SceneManager.Handle++;
        Poll();
        Expect(remote.animator.Visible && ModelAssets.Created == created, "scene transition reuses loaded model");
        remote.entity.PackedValue = 2;
        Poll();
        Expect(!remote.animator.Visible, "unconfirmed network identity cannot inherit the old view");
        remote.entity.PackedValue = 1;
        Time.unscaledTime += 1;
        peers.Tick(catalog, "", local, default);
        peers.Animate();
        Expect(!remote.animator.Visible, "explicit stock selection removes the view despite cached assets");
        Time.unscaledTime += 1;
        Poll();
        Until(() => remote.animator.Visible, Poll);
        Expect(ModelAssets.Created == created + 1, "explicit stock frees unused model");
        var twin = new CharacterLoader();
        twin.entity.PackedValue = 9;
        twin.state = new IPlayerState { ConnectionId = 2, PlayerId = "second", Pointer = 9 };
        World.World.Add(twin);
        BoltChannel.Second = true;
        Time.unscaledTime += 1;
        Poll();
        Expect(twin.animator.Visible && remote.animator.Visible && ModelAssets.Created == created + 1,
            "two players share assets but own independent views");
        BoltChannel.Second = false;
        Time.unscaledTime += 1;
        Poll();
        Expect(!twin.animator.Visible && remote.animator.Visible && ModelAssets.Created == created + 1,
            "departing twin cannot release the other player's model");
        World.World.Remove(twin);
        remote.entity.PackedValue = 42;
        SceneManager.Handle++;
        Poll();
        Expect(remote.animator.Visible, "learned player and connection project onto replacement entity");
        remote.state.PlayerId = "newcomer";
        SceneManager.Handle++;
        Poll();
        Expect(!remote.animator.Visible, "reused connection alone cannot claim another appearance");
        remote.state.PlayerId = "player";
        remote.entity.PackedValue = 1;
        SceneManager.Handle++;
        Poll();
        peers.Dispose();

        var ending = new Survival { m_failEnding1 = new() { name = "Loss" }, m_winEnding = new() { name = "Win" } };
        World.World.Add(ending);
        var cut = new CutsceneCharacterLoader();
        var actor = cut.transform.Owner;
        void Cut(IPlayerState state) => Hook("Cutscene", cut, state, cut.transform);
        void BodyFrame() { Time.unscaledTime += .12f; SceneBodies.Animate(); }
        actor.gameObject.activeInHierarchy = false;
        Cut(remote.state);
        Time.unscaledTime += 16;
        BodyFrame();
        Expect(BodyCount == 1 && !actor.Visible, "delayed cutscene entrance survives the grab timeout");
        actor.gameObject.activeInHierarchy = true;
        Until(() => actor.Visible, BodyFrame);
        Expect(actor.Expression == PlayerFace.Normal, "intro stays neutral");
        ending.m_activeEnding = new GameObject { name = "Loss(Clone)" };
        BodyFrame();
        Expect(actor.Expression == PlayerFace.Closed, "defeat actor closes eyes");
        ending.m_activeEnding = ending.m_winEnding;
        BodyFrame();
        Expect(actor.Expression == PlayerFace.Normal, "victory actor resumes normal expression");
        World.World.Remove(ending);
        actor.gameObject.activeInHierarchy = false;
        BodyFrame();
        Expect(!actor.Visible, "hidden cutscene actor");
        actor.gameObject.activeInHierarchy = true;
        BodyFrame();
        Expect(actor.Visible && actor.Attempts == 1, "cutscene resumes without another outfit event");
        remote.Destroyed = true;
        local.state = new IPlayerState { Pointer = 3, ConnectionId = 5, PlayerId = "local" };
        SceneBodies.Remember(local, catalog.Find("studio.test"));
        Cut(new IPlayerState { Pointer = 2 });
        Until(() => actor.Visible, BodyFrame);
        Expect(actor.Visible, "ending preserves destroyed network player's choice");
        Cut(new IPlayerState { Pointer = 2, PlayerId = "stranger" });
        BodyFrame();
        Expect(BodyCount == 0 && !actor.Visible, "reused connection does not inherit another player's model");
        SceneManager.Handle++;
        Cut(new IPlayerState { Pointer = 2 });
        BodyFrame();
        Expect(BodyCount == 0 && !actor.Visible, "selection cannot cross a scene change");
        SceneBodies.Remember(local, catalog.Find("studio.test"));
        CheckCaptures(catalog, local, Expect, Until);

        var scene = new Survival();
        var boss = new SurvivalAzazelBehaviour();
        boss.animator.Failures = 1;
        boss.animator.cullingMode = AnimatorCullingMode.CullCompletely;
        World.World.AddRange([scene, boss]);
        using var monsters = new MonsterViews();
        void Tick() { monsters.Update(catalog, default); monsters.Animate(); }
        var inmate = new Animator { avatar = new Avatar { name = "InmateLPAvatar" } };
        scene.m_MollyIntro = new Survival { m_Inmate = new GameObject { Rigs = [inmate] } };
        Until(() => boss.animator.Attempts > 0 && inmate.Visible, Tick);
        var intro = new Animator { avatar = new Avatar { name = "AzazelAprilAvatar" } };
        scene.m_ManorIntro = new Survival { m_IntroApril = new GameObject { Rigs = [intro] } };
        Time.unscaledTime += .02f;
        Tick();
        Expect(intro.Visible, "dynamic intro binds before the next scan");
        scene.m_ManorIntro.m_IntroApril = null;
        Tick();
        Expect(!intro.Visible && inmate.Visible, "removed intro actor releases independently");
        Expect(boss.animator.Attempts == 1, "intro change respects boss retry delay");
        Time.unscaledTime += 1;
        Tick();
        Expect(boss.animator.Visible, "live monster recovers");
        Expect(boss.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate, "live boss also protects a culled controller");
        boss.enabled = boss.animator.enabled = boss.animator.isInitialized = false;
        var demon = new SurvivalDemonBehaviour();
        demon.animator.avatar.name = "CultistNewAvatar";
        var wheelchair = new SurvivalDemonBehaviour();
        wheelchair.animator.avatar.name = "InmateLPAvatar";
        demon.animator.cullingMode = wheelchair.animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        World.World.Add(wheelchair);
        var skin = demon.bodyRenderers[0];
        skin.rootBone = new Transform { Owner = demon.animator };
        World.World.Add(demon);
        void Scan() { Time.unscaledTime += 1; Tick(); }
        Scan();
        Expect(boss.animator.Visible && boss.animator.Attempts == 2, "disabled boss keeps the original pose reader");
        Expect(!boss.animator.enabled && boss.animator.cullingMode == AnimatorCullingMode.CullCompletely,
            "disabled boss keeps the death pose without forcing animation");
        Expect(demon.animator.Visible && demon.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate,
            "live crawling demon keeps writing bones");
        Expect(wheelchair.animator.Visible && wheelchair.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate,
            "live wheelchair inmate keeps writing bones");
        wheelchair.bodyRenderers[0].enabled = false;
        Tick();
        Expect(!wheelchair.animator.Visible && wheelchair.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms &&
            demon.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate, "hiding one actor restores only its own mode");
        wheelchair.bodyRenderers[0].enabled = true;
        Tick();
        Expect(wheelchair.animator.Visible && wheelchair.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate,
            "reactivated inmate resumes updates");
        World.World.Remove(wheelchair);
        demon.enabled = demon.animator.enabled = demon.animator.isInitialized = false;
        var rb = new Rigidbody { transform = skin.rootBone };
        demon.rigRigidbodies = [rb];
        Scan();
        Expect(demon.animator.Visible && demon.animator.Attempts == 1, "same bones continue through ragdoll");
        Expect(!demon.animator.enabled && demon.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms &&
            !rb.isKinematic, "same-rig physics retains control");
        Expect(!wheelchair.animator.Visible && wheelchair.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms,
            "unbinding a visible inmate restores its original mode");
        demon.animator.enabled = demon.animator.isInitialized = true;
        var doll = new Animator { enabled = false, cullingMode = AnimatorCullingMode.CullCompletely };
        skin.rootBone = new Transform { Owner = doll };
        Tick();
        Expect(!doll.Visible && demon.animator.Visible, "unrelated physics cannot redirect a pose");
        Expect(demon.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate, "resumed animator is protected");
        rb.transform = skin.rootBone;
        rb.isKinematic = true;
        Tick();
        Expect(!doll.Visible, "kinematic bones do not trigger handoff");
        rb.isKinematic = false;
        doll.avatar.isHuman = false;
        Tick();
        Expect(!doll.Visible && doll.Attempts == 0, "non-humanoid physics cannot take over");
        doll.avatar.isHuman = true;
        Tick();
        Expect(doll.Visible && !demon.animator.Visible, "visible physical skeleton takes over immediately");
        Expect(demon.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms &&
            !doll.enabled && doll.cullingMode == AnimatorCullingMode.CullCompletely && !rb.isKinematic,
            "handoff releases the original animator and leaves the physical rig untouched");
        rb.isKinematic = true;
        demon.animator.gameObject.activeInHierarchy = false;
        Scan();
        Expect(doll.Visible && doll.Attempts == 1, "settled body survives original rig deactivation");
        doll.gameObject.activeInHierarchy = false;
        Tick();
        Expect(!doll.Visible, "inactive physics skeleton hides the replacement");
        demon.animator.gameObject.activeInHierarchy = true;
        skin.rootBone = new Transform { Owner = demon.animator };
        Tick();
        Expect(!doll.Visible && demon.animator.Visible, "return to the original skeleton");
        Expect(demon.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate &&
            doll.cullingMode == AnimatorCullingMode.CullCompletely, "only the original animation resumes");
        demon.Destroyed = true;
        Scan();
        Expect(demon.animator.Visible, "visible body outlives destroyed AI");
        Plugin.Monsters = new("studio.test", "studio.test", new Dictionary<Target, string>
        {
            [Target.Cultist] = MonsterOutfits.Original
        });
        Scan();
        Expect(!demon.animator.Visible && boss.animator.Visible &&
            demon.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms,
            "a shared VRM does not keep a dismissed corpse slot alive");
        Plugin.Monsters = new("studio.test", "studio.test");
        demon.Destroyed = false;
        Scan();
        Expect(demon.animator.Visible, "respawn uses the selected VRM again");
        demon.Destroyed = true;
        skin.enabled = false;
        Scan();
        Expect(!demon.animator.Visible && demon.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms,
            "despawned body releases its replacement and animation override");
        boss.bodyRenderers[0].enabled = false;
        Tick();
        Expect(!boss.animator.Visible, "hidden boss does not leave a floating model");
        var sam = new Animator { avatar = new Avatar { name = "SamLeatherJacketAvatar" }, Failures = 1 };
        var ghosts = Enumerable.Range(0, 11).Select(_ => new Animator { avatar = new Avatar { name = "GhostAvatar" } }).ToArray();
        scene.m_activeEnding = new GameObject { Rigs = [sam, .. ghosts] };
        Tick();
        Expect(sam.Attempts == 1 && !sam.Visible, "ending failure isolated");
        Tick();
        Expect(sam.Attempts == 1 && !inmate.Visible, "failed cinematic rig waits; intro ends");
        Time.unscaledTime += 1;
        Tick();
        Expect(sam.Visible && sam.Attempts == 2, "cinematic monster recovers");
        sam.enabled = false;
        Scan();
        Expect(sam.Visible, "ending remains visible after animator shutdown");
        Expect(ghosts.All(g => g.Visible && g.Attempts == 1), "other rigs not rebuilt");
        scene.m_activeEnding = null;
        Tick();
        Expect(!sam.Visible && ghosts.All(g => !g.Visible), "ending cleanup");
        foreach (var mode in new[] { AnimatorCullingMode.CullUpdateTransforms, AnimatorCullingMode.CullCompletely })
        {
            var nathan = new Animator { avatar = new Avatar { name = "AzazelNathanAvatar" }, cullingMode = mode };
            scene.m_activeEnding = new GameObject { Rigs = [nathan] };
            Tick();
            Expect(nathan.Visible && nathan.cullingMode == AnimatorCullingMode.AlwaysAnimate,
                "Nathan ending updates bones without a visible prop");
            nathan.gameObject.activeInHierarchy = false;
            Tick();
            Expect(!nathan.Visible && nathan.cullingMode == mode, "hidden cinematic actor restores culling");
            nathan.gameObject.activeInHierarchy = true;
            Tick();
            Expect(nathan.Visible && nathan.cullingMode == AnimatorCullingMode.AlwaysAnimate,
                "reactivated cinematic actor resumes bone updates");
            scene.m_activeEnding = null;
            Tick();
            Expect(!nathan.Visible && nathan.cullingMode == mode, "ending releases original animator mode");
        }
        var introNathan = new Animator
        {
            avatar = new Avatar { name = "AzazelNathanAvatar" },
            cullingMode = AnimatorCullingMode.CullUpdateTransforms,
            isInitialized = false
        };
        scene.m_SlaughterhouseIntro = new Survival { m_IntroNathan = new GameObject { Rigs = [introNathan] } };
        Tick();
        Expect(!introNathan.Visible && introNathan.Attempts == 0, "intro waits for Nathan's humanoid initialization");
        introNathan.isInitialized = true;
        Tick();
        Expect(introNathan.Visible && introNathan.cullingMode == AnimatorCullingMode.AlwaysAnimate,
            "intro Nathan animates without a live boss controller");
        var liveNathan = new AzazelNathanBehaviour();
        liveNathan.animator.avatar = introNathan.avatar;
        World.World.Add(liveNathan);
        scene.m_SlaughterhouseIntro.m_IntroNathan = null;
        Tick();
        Expect(!introNathan.Visible && introNathan.cullingMode == AnimatorCullingMode.CullUpdateTransforms &&
            liveNathan.animator.Visible, "Nathan intro releases to the separate AI actor");
        World.World.Remove(liveNathan);
        Scan();
        CheckZara(Scan, Tick, Expect);
        var sourceRoot = new Transform { localPosition = new(12, 3, 15) };
        var sourceHip = new Transform { name = "mixamorig:Hips", parent = sourceRoot, localPosition = new(0, .2f, 0) };
        var sourceArm = new Transform { name = "mixamorig:LeftArm", parent = sourceHip };
        var hipCopy = new Transform { name = sourceHip.name };
        var armCopy = new Transform { name = sourceArm.name, parent = hipCopy };
        var firstPose = new CorpsePose();
        firstPose.Bind(sourceHip, hipCopy);
        firstPose.Bind(sourceArm, armCopy);
        var otherPose = new CorpsePose();
        var otherArm = new Transform { name = sourceArm.name, localRotation = Quaternion.Euler(9, 7, 4) };
        var otherCopy = new Transform { name = sourceArm.name };
        otherPose.Bind(otherArm, otherCopy);
        for (int frame = 0; frame < 4; frame++)
        {
            sourceRoot.localPosition = new(frame, 3, 9);
            sourceRoot.localRotation = Quaternion.Euler(0, frame * 30, 0);
            sourceArm.localRotation = Quaternion.Euler(15 * frame, 1, 2);
            sourceHip.localPosition = new(0, .2f + .01f * frame, 0);
            firstPose.Capture();
            otherPose.Capture();
            Expect(hipCopy.position == sourceHip.localPosition && armCopy.localRotation == sourceArm.localRotation &&
                otherCopy.localRotation == otherArm.localRotation && firstPose.Joint(sourceArm.name) == sourceArm,
                "generic limbs refresh without inheriting scene placement or sharing another corpse's pose");
        }
        var looseHead = new GameObject();
        var altarHead = new GameObject { activeInHierarchy = false };
        DollHeadView.Loose.AddRange([looseHead, altarHead]);
        var toy = new DollBehaviour();
        toy.animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        toy.HeadRenderers[0].enabled = false;
        var spirit = new PurgatoryGhostBehaviour { m_Animator = new() };
        var slaughter = new CorpseBehaviour { m_Animator = new() };
        var corpse = new PurgatoryCorpseBehaviour { m_Animator = new() };
        slaughter.m_Animator.avatar.name = "CorpseAvatar";
        slaughter.m_Animator.avatar.isHuman = false;
        slaughter.m_Animator.cullingMode = corpse.m_Animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        corpse.m_Animator.avatar.name = "CorpseAvatar";
        corpse.m_Animator.avatar.isHuman = false;
        World.World.AddRange([toy, spirit, corpse, slaughter]);
        Plugin.Monsters = new("studio.test", "studio.test");
        Scan();
        Expect(slaughter.m_Animator.Visible && slaughter.m_Animator.cullingMode == AnimatorCullingMode.AlwaysAnimate &&
            corpse.m_Animator.cullingMode == AnimatorCullingMode.AlwaysAnimate, "both Generic corpse animators keep updating");
        Expect(!toy.animator.Visible && spirit.m_Animator.Visible && corpse.m_Animator.Visible, "purgatory and offering separation");
        Plugin.Monsters = new("", "", Offering: "studio.test");
        Scan();
        Expect(!slaughter.m_Animator.Visible && slaughter.m_Animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms &&
            corpse.m_Animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms, "both corpse culling modes restored");
        Expect(DollHeadView.Visible.SetEquals([looseHead]), "only the active loose head has an offering VRM");
        looseHead.activeInHierarchy = false;
        altarHead.activeInHierarchy = true;
        Tick();
        Expect(DollHeadView.Visible.SetEquals([altarHead]), "pickup hides loose head and altar can display it");
        DollHeadView.Loose.Remove(looseHead);
        Expect(toy.animator.Visible && !spirit.m_Animator.Visible && !corpse.m_Animator.Visible, "offering only");
        Expect(toy.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate,
            "headless live doll must write bones while its original body is suppressed");
        toy.HeadRenderers[0].enabled = true;
        toy.animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        Tick();
        Expect(toy.animator.Visible && toy.animator.Attempts == 1 &&
            toy.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate, "reattached head retains live pose source");
        toy.BodyRenderers[0].enabled = false;
        Tick();
        Expect(!toy.animator.Visible && toy.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms,
            "hidden carried doll restores native culling");
        toy.BodyRenderers[0].enabled = true;
        Tick();
        Expect(toy.animator.Visible && toy.animator.cullingMode == AnimatorCullingMode.AlwaysAnimate,
            "dropped doll resumes bone updates");
        World.World.RemoveAll(o => o == spirit || o == corpse || o == slaughter);
        var future = new SurvivalDemonBehaviour();
        future.animator.avatar.name = "UnlistedHumanoid";
        var ghost = new Animator { avatar = new Avatar { name = "GhostAvatar" } };
        var animal = new Animator { avatar = new Avatar { name = "Animal", isHuman = false } };
        var enemy = new EntityEventListener<IEnemyBasicState>();
        enemy.gameObject.Rigs = [ghost, animal];
        World.World.AddRange([future, enemy]);
        Plugin.Monsters = new("studio.test", "studio.test", new Dictionary<Target, string>
        {
            [Target.Inmate] = MonsterOutfits.Original, [Target.Ghost] = MonsterOutfits.Original
        });
        Scan();
        Expect(!toy.animator.Visible && toy.animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms,
            "removing doll VRM restores native animator settings");
        Expect(DollHeadView.Visible.Count == 0, "original selection releases detached head");
        DollHeadView.Loose.Clear();
        World.World.Remove(toy);
        Expect(future.animator.Visible && !ghost.Visible && !animal.Visible && !inmate.Visible,
            "unlisted humanoid inherits, live and scene stock overrides");
        Plugin.Monsters = new("studio.test", "", new Dictionary<Target, string>
        {
            [Target.Ghost] = "studio.test", [Target.Inmate] = "studio.test"
        });
        Scan();
        Expect(!future.animator.Visible && ghost.Visible && inmate.Visible && !animal.Visible,
            "individual selections above stock category");
        Plugin.Monsters = new("studio.test", "studio.test");
        Scan();
        Expect(future.animator.Visible && ghost.Visible && inmate.Visible, "inheriting after reset");
        monsters.Toggle();
        Expect(!monsters.Guest && !monsters.Personal, "host cannot enable a guest override");
        Photon.Bolt.BoltNetwork.Server = new();
        Scan();
        monsters.Toggle();
        Expect(monsters.Guest && monsters.Personal, "guest can use personal monster choices");
        Scan();
        Expect(monsters.Personal, "next scan preserves the round override");
        monsters.Toggle();
        Expect(monsters.Guest && !monsters.Personal, "guest can follow host again");
        monsters.Toggle();
        Photon.Bolt.BoltNetwork.Server = null;
        Scan();
        Expect(!monsters.Guest && !monsters.Personal, "override cleared on disconnect");
        World.World.Clear();
        check(errors.Count == 0, string.Join(", ", errors));
    }

    private static void CheckCaptures(Catalog catalog, CharacterLoader local, Action<bool, string> expect,
        Action<Func<bool>, Action> until)
    {
        SceneBodies.Install();
        var peer = new CharacterLoader { state = new() { Pointer = 9, PlayerId = "peer", ConnectionId = 42 } };
        var model = catalog.Find("studio.test");
        var carrier = new AzazelNathanBehaviour();
        var doll = carrier.knockoutRagdoll;
        void Tick() => SceneBodies.Animate();
        void Pickup(SurvivalAzazelBehaviour owner, CharacterLoader victim) =>
            Hook(HarmonyLib.Harmony.Patches[(owner.GetType(), "OnPlayerPickedUpEvent")].Name,
                owner, owner.entity, victim.entity);
        void Release(SurvivalAzazelBehaviour owner, CharacterLoader victim) =>
            Hook("Released", owner, victim.entity);
        void Knockout(SurvivalAzazelBehaviour owner, CharacterLoader victim) =>
            Hook(HarmonyLib.Harmony.Patches[(owner.GetType(), "OnKnockoutEvent")].Name,
                owner, owner.entity, victim.entity);
        Hook("Capture", carrier, new BoltEntity(), peer.entity);
        expect(BodyCount == 0, "unrelated carrier ignores pickup");
        Pickup(carrier, peer);
        Tick();
        expect(BodyCount == 1 && !doll.animator.Visible, "spectator waits for remote selection");
        SceneBodies.Remember(peer, model);
        until(() => doll.animator.Visible, Tick);
        expect(SceneBodies.CarriedBody(peer) == doll && !SceneBodies.CarriedBody(new CharacterLoader()),
            "camera only follows the actual victim");
        expect(doll.animator.Expression == PlayerFace.Frightened && doll.animator.Speaker == peer,
            "pickup keeps victim voice on the substitute body");
        Hook("Grab", carrier, peer.entity);
        Knockout(carrier, peer);
        Tick();
        expect(BodyCount == 1 && doll.animator.Attempts == 1, "base, map and grab callbacks share one binding");
        expect(doll.animator.Expression == PlayerFace.Frightened, "Nathan waits for impact");
        Hook(HarmonyLib.Harmony.Patches[(typeof(AzazelNathanBehaviour), "BloodSpurt")].Name, carrier);
        Tick();
        expect(doll.animator.Expression == PlayerFace.Closed, "Nathan impact closes eyes");
        Time.unscaledTime += 18;
        Tick();
        doll.animator.gameObject.activeInHierarchy = false;
        Tick();
        expect(!doll.animator.Visible && BodyCount == 1, "execution hides without dropping player identity");
        doll.animator.gameObject.activeInHierarchy = true;
        Tick();
        expect(doll.animator.Visible && doll.animator.Attempts == 1, "long capture resumes without rebuilding");
        carrier.knockoutRagdoll = null;
        Tick();
        expect(doll.animator.Visible && BodyCount == 1, "null frame does not flash the outgoing skin");
        doll.gameObject.activeInHierarchy = false;
        Tick();
        expect(!doll.animator.Visible && BodyCount == 1, "hidden outgoing body leaves no floating replacement");
        doll.gameObject.activeInHierarchy = true;
        carrier.knockoutRagdoll = doll;
        Tick();
        expect(doll.animator.Visible && doll.animator.Attempts == 1, "same ragdoll resumes after null frame");
        var vent = carrier.knockoutRagdoll = new KnockoutRagdoll();
        Tick();
        expect(vent.animator.Visible && !doll.animator.Visible, "vent execution switches to new body immediately");
        var old = vent.animator;
        vent.animator = new Animator { isInitialized = false };
        Tick();
        expect(!old.Visible && vent.animator.Attempts == 0, "wait for replacement humanoid");
        vent.animator.isInitialized = true;
        Tick();
        expect(vent.animator.Visible, "new animator binds without pickup");
        vent.animator.avatar = new Avatar();
        Tick();
        expect(vent.animator.Attempts == 2, "avatar change replaces pose handles");
        vent.renderers[0] = new SkinnedMeshRenderer();
        Tick();
        expect(vent.animator.BoundParts.Single() == vent.renderers[0], "same-size renderer swap is rebound");
        vent.renderers[0].enabled = false;
        Tick();
        expect(!vent.animator.Visible, "hidden renderer hides replacement");
        vent.renderers[0].enabled = true;
        Tick();
        expect(vent.animator.Visible && vent.animator.Attempts == 3, "re-enabled renderer resumes");
        vent.animator = new Animator { Failures = 1 };
        Tick();
        Tick();
        expect(!vent.animator.Visible && vent.animator.Attempts == 1, "execution retry is throttled");
        Time.unscaledTime += .3f;
        Tick();
        expect(vent.animator.Visible, "execution recovers from transient failure");
        Pickup(carrier, local);
        Release(carrier, peer);
        until(() => vent.animator.Visible, Tick);
        expect(vent.animator.Expression == PlayerFace.Frightened && vent.animator.Speaker == local,
            "new victim does not inherit the previous execution");
        expect(BodyCount == 1, "late release cannot clear next victim using the same model");
        Release(carrier, local);
        expect(BodyCount == 0 && !vent.animator.Visible, "release restores original body");

        foreach (var owner in new SurvivalAzazelBehaviour[] { new(), new AzazelZaraBehaviour(),
            new AzazelSamBehaviour(), new AzazelAprilBehaviour(), new AzazelKaiBehaviour() })
        {
            Pickup(owner, peer);
            until(() => owner.knockoutRagdoll.animator.Visible, Tick);
            owner.knockoutRagdoll.gameObject.activeInHierarchy = false;
            Tick();
            owner.knockoutRagdoll.gameObject.activeInHierarchy = true;
            Tick();
            expect(owner.knockoutRagdoll.animator.Visible, owner.GetType().Name + " resumes remote victim");
            Release(owner, peer);
            Knockout(owner, local);
            until(() => owner.knockoutRagdoll.animator.Visible, Tick);
            if (owner is AzazelSamBehaviour or AzazelKaiBehaviour)
            {
                string cue = owner is AzazelSamBehaviour ? "OnKnockoutBreakNeck" : "OnKaiKnockoutHit";
                Hook(HarmonyLib.Harmony.Patches[(owner.GetType(), cue)].Name, owner);
                Tick();
            }
            expect(owner.knockoutRagdoll.animator.Expression == PlayerFace.Closed, "execution " + owner.GetType().Name);
            Release(owner, local);
            expect(BodyCount == 0 && !owner.knockoutRagdoll.animator.Visible, owner.GetType().Name + " knockout-only release");
        }
        Knockout(carrier, peer);
        until(() => vent.animator.Visible, Tick);
        peer.entity.IsAttached = false;
        Tick();
        expect(BodyCount == 0 && !vent.animator.Visible, "victim disconnect releases the execution body");
        peer.entity.IsAttached = true;
        var stranger = new CharacterLoader();
        Pickup(carrier, stranger);
        Tick();
        expect(!vent.animator.Visible, "unknown player does not inherit the previous outfit");
        Release(carrier, stranger);
        Pickup(carrier, peer);
        until(() => vent.animator.Visible, Tick);
        carrier.knockoutRagdoll = null;
        Tick();
        Time.unscaledTime += 16;
        Tick();
        expect(BodyCount == 0 && !vent.animator.Visible, "a stale outgoing body cannot renew its own lease");
        var removed = new SurvivalAzazelBehaviour();
        Pickup(removed, local);
        until(() => removed.knockoutRagdoll.animator.Visible, Tick);
        removed.Destroyed = true;
        Tick();
        expect(BodyCount == 0 && !removed.knockoutRagdoll.animator.Visible, "destroyed carrier releases the victim");
        carrier.knockoutRagdoll = null;
        Pickup(carrier, peer);
        Time.unscaledTime += 16;
        Tick();
        expect(BodyCount == 0, "unresolved pickup expires");
        Pickup(carrier, peer);
        SceneManager.Handle++;
        Tick();
        expect(BodyCount == 0, "scene change ends capture even without a release event");
        SceneBodies.Uninstall();
    }

    private static void CheckZara(Action scan, Action tick, Action<bool, string> expect)
    {
        var zara = new AzazelZaraBehaviour();
        World.World.Add(zara);
        var rig = zara.animator;
        var spider = new Avatar { name = "AzazelZaraSpiderAvatar", isHuman = false };
        rig.avatar = zara.humanAvatar;
        var human = new Transform { Scale = .8f };
        var hip = new Transform { parent = human };
        var hat = new SkinnedMeshRenderer { transform = new Transform { parent = hip } };
        zara.santaHatRenderers = [new(), hat];
        var skins = zara.humanForm.Skins = [new(), new() { enabled = false }, new() { enabled = false }];
        scan();
        expect(rig.Attempts == 0, "Zara waits for human bones instead of binding the spider");
        rig.transform.Children["HumanArmature/hip.001"] = hip;
        scan();
        expect(rig.Visible && rig.Skeleton == new HumanoidRig(human, hip), "Zara reads and anchors at the human root");
        expect(rig.Skeleton?.Root.Scale == .8f, "Zara preserves authored armature scale");
        var resized = new Transform { Scale = .65f };
        hip.parent = resized;
        scan();
        expect(rig.Skeleton?.Root == resized && rig.Skeleton?.Root.Scale == .65f, "a replaced armature rebinds at its own scale");
        expect(rig.BoundParts.SequenceEqual(skins.Append(hat)), "Zara hides all human LODs and only the human hat");
        skins[0].enabled = false;
        skins[2].enabled = true;
        tick();
        expect(rig.Visible && rig.Attempts == 2, "human LOD switch keeps the same pose reader");
        zara.humanForm.activeInHierarchy = false;
        tick();
        expect(!rig.Visible, "human form deactivation hides VRM before the next scan");
        rig.avatar = spider;
        zara.humanForm.activeInHierarchy = true;
        scan();
        expect(!rig.Visible && rig.Attempts == 2, "spider avatar never receives the human replacement");
        rig.avatar = zara.humanAvatar;
        scan();
        expect(rig.Visible && rig.Attempts == 3, "Zara rebinds on return to human form");
        rig.avatar = spider;
        tick();
        expect(!rig.Visible, "avatar swap alone releases human visibility immediately");
    }
}
