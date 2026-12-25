// SPDX-License-Identifier: AGPL-3.0-only
using Cinemachine;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.UI;

// A new director and brain render to a private texture. No PlayEnding,
// game-over callbacks, match state, achievement or networking calls.
internal sealed class EndingCinema : IDisposable
{
    private readonly Ending ending;
    private readonly int count;
    private readonly EndingLocation location;
    private GameObject set;
    private PlayableDirector director;
    private CinemachineBrain brain;
    private Camera camera;
    private Light fill;
    private RenderTexture surface;
    private readonly ModelAssets assets;
    private readonly Avatar avatar;
    private readonly List<Performer> cast = new();
    private StockPreview extras;
    private IdlePreview rig;
    private IEnumerator<string> build;
    private EndingCrawl[] motion;
    private EndingEffects effects;
    private Camera mirror;
    private Scene stageScene;
    private EndingWorld world;
    private Animator april;
    private float strike;
    private bool ready;
    private readonly List<Renderer> excluded = new();
    private readonly List<Renderer> suppressed = new();
    private readonly List<Terrain> menuGround = new();
    private readonly List<Terrain> hiddenGround = new();
    internal RenderTexture Surface => surface;
    // Share only the immutable avatar definition and model assets. Each track
    // drives its own humanoid, blend shapes and spring simulation.
    private sealed class Performer(Animator source) : IDisposable
    {
        private readonly FacePlayer face = new();
        private PoseHandle reader, writer;
        private Transform hip;
        private SpringPlayer springs;

        internal void Bind(ModelAssets model, Avatar definition)
        {
            foreach (var part in source.GetComponentsInChildren<Renderer>(true)) part.enabled = false;
            var pivot = new GameObject("CG model").transform;
            pivot.SetParent(source.transform, false);
            var body = new GameObject("Model").transform;
            body.SetParent(pivot, false);
            var (nodes, bones, height) = model.Instantiate(body, 31, face, null);
            if (!float.IsFinite(height) || height <= 0) throw new InvalidDataException("Invalid model height");
            AvatarDefinition.NameJoints(nodes);
            writer = new PoseHandle(definition, body);
            reader = new PoseHandle(source.avatar, source.transform);
            pivot.localScale = Vector3.one * (1.8f / height);
            hip = bones[BoneSlot.Hips];
            if (model.Springs is { Segments.Length: > 0 } rig)
                springs = new SpringPlayer(rig, nodes, Mathf.Abs(body.lossyScale.x));
        }

        internal void Sample(IdlePreview idle, float time, float seconds, bool reset)
        {
            idle.Transfer(reader, source.transform, source.humanScale, writer);
            springs?.Animate(hip.position, seconds, reset);
            face.Animate(null, seconds, reset, idle.Profile.Expression, time);
        }

        public void Dispose()
        {
            reader?.Dispose();
            writer?.Dispose();
        }
    }

    internal EndingCinema(Ending ending, int players, ModelAssets assets, Avatar avatar)
    {
        this.ending = ending;
        this.assets = assets;
        this.avatar = avatar;
        count = ending.PlayerCount(players);
        location = new EndingLocation(ending);
    }

    internal bool Prepare()
    {
        if (!location.Ready()) return false;
        if (ready) return true;
        build ??= Create();
        if (build.MoveNext()) return false;
        build.Dispose();
        build = null;
        ready = true;
        return true;
    }

    private IEnumerator<string> Create()
    {
        var game = location.Game;
        var prefabs = new[] { game.m_winEnding, game.m_failEnding1, game.m_failEnding2, game.m_failEnding3 };
        var prefab = prefabs.Single(p => p && p.GetComponentInChildren<PlayableDirector>(true)?.playableAsset?.name == ending.Director);
        set = new GameObject("VRM ending screening");
        set.SetActive(false);
        stageScene = SceneManager.CreateScene("VRM set " + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters { localPhysicsMode = LocalPhysicsMode.Physics3D });
        SceneManager.MoveGameObjectToScene(set, stageScene);
        var active = SceneManager.GetActiveScene();
        if (active.handle != game.gameObject.scene.handle)
        {
            foreach (var root in game.gameObject.scene.GetRootGameObjects())
            {
                // In a match the spawn managers hide their coloured placement meshes.
                foreach (var marker in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (marker && Ending.IsSpawnMarker(marker.name))
                        excluded.Add(marker);
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                    if (light && light.GetComponent<MeshRenderer>() is { } mesh && mesh && !mesh.sharedMaterial)
                        excluded.Add(mesh);
            }
            // Terrain is a Behaviour, so Renderer.forceRenderingOff misses it.
            foreach (var root in active.GetRootGameObjects())
            {
                foreach (var terrain in root.GetComponentsInChildren<Terrain>(true)) menuGround.Add(terrain);
                foreach (var part in root.GetComponentsInChildren<Renderer>(true))
                    if (part && part.gameObject.layer != 31) excluded.Add(part);
            }
        }
        void Exclude(GameObject obj)
        {
            if (!obj) return;
            foreach (var child in obj.GetComponentsInChildren<Renderer>(true)) excluded.Add(child);
        }
        void ExcludeSet(IEnumerable<GameObject> objects)
        {
            if (objects != null) foreach (var obj in objects) Exclude(obj);
        }
        if (ending.Number == 0) ExcludeSet(game.m_WinEndingObjectsToDisable);
        switch ((ending.Map, ending.Number))
        {
            case (Target.Anna, 3):
                Exclude(game.m_failEnding3Armchair);
                if (game.m_failEnding3DoorsToOpen != null)
                    foreach (var door in game.m_failEnding3DoorsToOpen)
                        if (door) Exclude(door.gameObject);
                break;
            case (Target.Molly, 3): ExcludeSet(game.m_AsylumMorgueEndingObjectsToDisable); break;
            case (Target.Zara, 1): Exclude(game.m_innCaveEndingPumpkin); break;
            case (Target.Sam, 3): ExcludeSet(game.m_TownSaloonEndingObjectsToDisable); break;
            case (Target.Nathan, 1): ExcludeSet(game.m_SlaughterhouseBoarEndingObjectsToDisable); break;
            case (Target.Nathan, 2): ExcludeSet(game.m_SlaughterhouseDunkerEndingObjectsToDisable); break;
            case (Target.Nathan, 3): ExcludeSet(game.m_SlaughterhouseKitchenEndingObjectsToDisable); break;
            case (Target.April, 0): ExcludeSet(game.m_ManorWinEndingObjectsToDisable); break;
            case (Target.April, 2): ExcludeSet(game.m_ManorGraveEndingObjectsToDisable); break;
            case (Target.Kai, 0): ExcludeSet(game.m_CarnivalWinEndingObjectsToDisable); break;
            case (Target.Kai, 1): ExcludeSet(game.m_CarnivalBalloonEndingObjectsToDisable); break;
            case (Target.Kai, 2): ExcludeSet(game.m_CarnivalCarouselEndingObjectsToDisable); break;
            case (Target.Kai, 3): ExcludeSet(game.m_CarnivalFunhouseEndingObjectsToDisable); break;
        }
        var scene = Object.Instantiate(prefab, set.transform, false);
        scene.SetActive(true);
        director = scene.GetComponentInChildren<PlayableDirector>(true);
        director.playOnAwake = false;
        director.timeUpdateMode = DirectorUpdateMode.Manual;
        foreach (var animator in scene.GetComponentsInChildren<Animator>(true))
        {
            animator.fireEvents = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        foreach (var script in scene.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (!script || script.GetIl2CppType().Namespace == "Cinemachine") continue;
            script.enabled = false;
        }
        var cues = new EndingSignals(scene, director);
        foreach (var receiver in scene.GetComponentsInChildren<SignalReceiver>(true))
            Object.Destroy(receiver);
        foreach (var c in scene.GetComponentsInChildren<Camera>(true)) c.enabled = false;
        if ((ending.Map, ending.Number) == (Target.April, 3))
            mirror = scene.GetComponentsInChildren<Camera>(true).Single(c => c.targetTexture);
        foreach (var audio in scene.GetComponentsInChildren<AudioSource>(true)) audio.playOnAwake = false;
        yield return "isolate director";
        var view = new GameObject("VRM ending camera");
        view.transform.SetParent(set.transform, false);
        camera = view.AddComponent<Camera>();
        if (game.m_endingCamera) camera.CopyFrom(game.m_endingCamera);
        camera.enabled = false;
        // Camera.CopyFrom does not include the child light used by the ending.
        var source = game.m_endingLight;
        if (source)
        {
            var lamp = new GameObject("VRM ending light");
            lamp.transform.SetParent(view.transform, false);
            lamp.transform.localPosition = source.transform.localPosition;
            lamp.transform.localRotation = source.transform.localRotation;
            fill = lamp.AddComponent<Light>();
            fill.enabled = false;
            fill.type = source.type;
            fill.range = source.range;
            fill.color = source.color;
            fill.intensity = source.intensity;
            fill.spotAngle = source.spotAngle;
            fill.innerSpotAngle = source.innerSpotAngle;
            fill.cullingMask = source.cullingMask | (1 << 31);
        }
        camera.cullingMask |= 1 << 31;
        camera.useOcclusionCulling = false;
        camera.aspect = 16f / 9;
        surface = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
        if (!surface.Create()) throw new InvalidOperationException("Cannot allocate ending preview");
        camera.targetTexture = surface;
        brain = view.AddComponent<CinemachineBrain>();
        brain.m_UpdateMethod = CinemachineBrain.UpdateMethod.ManualUpdate;
        var timeline = director.playableAsset.Cast<TimelineAsset>();
        var markers = scene.GetComponentsInChildren<Transform>(true);
        var players = new Animator[count];
        bool bound = false;
        for (int i = 0; i < timeline.outputTrackCount; i++)
        {
            var track = timeline.GetOutputTrack(i);
            if (track.TryCast<CinemachineTrack>())
            {
                director.SetGenericBinding(track, brain);
                bound = true;
            }
            else if (track.TryCast<SignalTrack>() || track.TryCast<MarkerTrack>())
                director.ClearGenericBinding(track);
            else if (track.TryCast<AnimationTrack>() && track.name.StartsWith("Player ", StringComparison.Ordinal))
            {
                int index = ending.TrackSeat(track.name);
                if (index < 0) continue;
                if (!ending.Includes(index, count))
                {
                    director.ClearGenericBinding(track);
                    continue;
                }
                var mount = markers.Single(t => ending.MatchesSeat(t.name, index) &&
                    !(ending.Map == Target.Nathan && ending.Number == 0 && t.localPosition.x == 0));
                if (extras == null)
                {
                    extras = new StockPreview(31);
                    rig = new IdlePreview(IdleProfile.StandingPlayer);
                    using var prepare = rig.Prepare(extras);
                    while (prepare.MoveNext()) yield return prepare.Current;
                }
                if (players[index]) throw new InvalidDataException("Duplicate seat " + track.name);
                mount.gameObject.SetActive(true);
                var member = extras.CastMember(mount);
                players[index] = member;
                director.SetGenericBinding(track, member);
            }
        }
        if (players.Any(player => !player) || !bound) throw new InvalidDataException("Incomplete director bindings " + ending.Director);
        foreach (var player in players) cast.Add(new Performer(player));
        motion = EndingCrawl.Prepare(scene, ending, count, cues).ToArray();
        effects = new EndingEffects(scene, ending, count, director, cues);
        if (ending.HasPhysics) world = new EndingWorld();
        if (ending.Map == Target.Sam && ending.Number == 1) world.Ghosts(scene);
        // Awake removes boars for empty network seats, even on a disabled
        // controller. The preview owns the cast and has no network seats.
        if ((ending.Map, ending.Number) == (Target.Nathan, 1))
        {
            Object.Destroy(scene.GetComponentInChildren<SlaughterhouseBoarEndingController>(true));
            yield return "isolate boar cast";
        }
        if ((ending.Map, ending.Number) == (Target.Kai, 1))
        {
            var balloons = scene.GetComponentInChildren<CarnivalBalloonEndingController>(true);
            world.Ropes(balloons, count, cues["CutRopes"], director);
            Object.Destroy(balloons);
            yield return "isolate balloon cast";
        }
        GameObject spadePrefab = null;
        if (ending.ManorStrike)
        {
            // Capture the prop before Awake can configure the cast from live players.
            var manor = scene.GetComponentInChildren<ManorWinEndingController>(true);
            spadePrefab = manor.SpadePrefab;
            april = manor.AzazelAprilAnimator;
            strike = cues["Decapitate"];
            Object.Destroy(manor);
            yield return "isolate manor cast";
        }
        set.SetActive(true);
        foreach (var player in players)
        {
            player.gameObject.SetActive(true);
            player.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        director.RebuildGraph();
        if (ending.ManorStrike)
        {
            // Sample the impact pose once. The authored joint between head
            // and spine stays connected when the animator releases the body.
            // Timeline integrates root motion from the first evaluation.
            // Binding at impact would place the crawl's end at its start.
            director.time = 0;
            director.Evaluate();
            director.time = strike;
            director.Evaluate();
            world.Ragdolls(april.gameObject, new[] { april }, game.gameObject.scene, strike);
            director.time = 0;
            director.Evaluate();
        }
        if (ending.RagdollTime is { } at)
        {
            director.time = at;
            director.Evaluate();
            world.Ragdolls(rig.PhysicsSource, players, game.gameObject.scene, at);
            director.time = 0;
            director.Evaluate();
        }
        if (assets != null)
            foreach (var member in cast)
            {
                member.Bind(assets, avatar);
                yield return "bind CG player";
            }
        if (spadePrefab)
        {
            var spade = Object.Instantiate(spadePrefab, players[0].GetBoneTransform(HumanBodyBones.RightHand), false);
            spade.SetActive(true);
        }
    }

    internal void Evaluate(IdlePreview idle, float time, float seconds, bool reset)
    {
        if (april && april.enabled != (time < strike)) april.enabled = time < strike;
        world?.Sample(time);
        director.time = Math.Min(time, Math.Max(0, director.duration - .00001));
        director.Evaluate();
        world?.Restore();
        foreach (var actor in motion) actor.Evaluate(time);
        effects.Evaluate(time);
        brain.ManualUpdate();
        if (assets != null)
            foreach (var member in cast) member.Sample(idle, time, seconds, reset);
    }

    internal void Render()
    {
        // Preserve the director's framing, including occlusion between actors.
        // Additive physics scenes still share a renderer. Hide the menu set
        // for this camera pass only, preserving existing visibility overrides.
        try
        {
            foreach (var part in excluded)
            {
                if (!part || part.forceRenderingOff || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                suppressed.Add(part);
                part.forceRenderingOff = true;
            }
            foreach (var terrain in menuGround)
            {
                if (!terrain || !terrain.isActiveAndEnabled) continue;
                hiddenGround.Add(terrain);
                terrain.enabled = false;
            }
            if (fill) fill.enabled = true;
            if (mirror && mirror.gameObject.activeInHierarchy) mirror.Render();
            camera.Render();
        }
        finally
        {
            if (fill) fill.enabled = false;
            foreach (var part in suppressed)
                if (part) part.forceRenderingOff = false;
            suppressed.Clear();
            foreach (var terrain in hiddenGround)
                if (terrain) terrain.enabled = true;
            hiddenGround.Clear();
        }
    }

    public void Dispose()
    {
        try
        {
            build?.Dispose();
            if (director && ready) director.Stop();
        }
        finally
        {
            foreach (var member in cast) member.Dispose();
            if (set) { set.SetActive(false); Object.Destroy(set); }
            world?.Dispose();
            if (stageScene.IsValid() && stageScene.isLoaded) SceneManager.UnloadSceneAsync(stageScene);
            rig?.Dispose();
            extras?.Dispose();
            if (surface) { surface.Release(); Object.Destroy(surface); }
            location.Dispose();
        }
    }
}
