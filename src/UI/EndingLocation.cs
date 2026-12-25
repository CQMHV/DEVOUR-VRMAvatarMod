// SPDX-License-Identifier: AGPL-3.0-only
using HarmonyLib;
using System.Reflection;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.SceneManagement;
using Delegate = Il2CppSystem.Delegate;
using Loaded = UnityEngine.Events.UnityAction<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode>;

namespace Devour.VRMAvatarMod.UI;

// Only the menu may own an additive set. Never unload a player's map.
internal sealed class EndingLocation : IDisposable
{
    private static EndingLocation owner;
    private readonly Harmony hooks = new(ModInfo.Id + ".cinema");
    private readonly int index;
    private readonly bool navigation;
    private Loaded loaded;
    private AsyncOperation loading, unloading;
    private Scene scene;
    private Exception error;
    private bool closed;
    internal Survival Game { get; private set; }

    internal static bool Available(Ending ending)
    {
        if (owner != null || ending == null || ending.BuildIndex <= 0) return false;
        int active = SceneManager.GetActiveScene().buildIndex;
        bool running = BoltNetwork.IsRunning;
        return ending.CanScreen(active, running, running && BoltNetwork.IsSinglePlayer,
            SceneManager.GetSceneByBuildIndex(ending.BuildIndex).IsValid());
    }

    internal EndingLocation(Ending ending)
    {
        if (!Available(ending)) throw new InvalidOperationException("Ending map unavailable");
        index = ending.BuildIndex;
        navigation = ending.NeedsNavigation;
        if (SceneManager.GetActiveScene().buildIndex == index)
        {
            Game = UnityEngine.Object.FindObjectOfType<Survival>();
            if (!Game || Game.IsEndingPlaying()) throw new InvalidOperationException("Match ending");
            return;
        }
        owner = this;
        try
        {
            // sceneLoaded runs before Start but after Awake. Isolate game and account
            // managers during activation, including their matching teardown calls.
            var prefix = new HarmonyMethod(typeof(EndingLocation), nameof(AllowManager));
            foreach (var type in new[] { typeof(Survival), typeof(GameUI), typeof(SurvivalVR),
                typeof(AchievementHelpers), typeof(ChallengeHelpers), typeof(OptionsHelpers),
                typeof(CharacterHelpers), typeof(RankHelpers), typeof(IngameStatsTracker),
                typeof(BGMController), typeof(LocalizationManager), typeof(SteamInventoryManager) })
                foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                    if (type.GetMethod(name, BindingFlags.Instance | BindingFlags.DeclaredOnly |
                        BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null) is { } method)
                        hooks.Patch(method, prefix);
            loaded = (Loaded)(Action<Scene, LoadSceneMode>)LoadedScene;
            SceneManager.sceneLoaded = Delegate.Combine(SceneManager.sceneLoaded, loaded).Cast<Loaded>();
            var options = new LoadSceneParameters { loadSceneMode = LoadSceneMode.Additive,
                localPhysicsMode = LocalPhysicsMode.Physics3D };
            loading = SceneManager.LoadSceneAsync(index, options);
            if (loading == null) throw new InvalidOperationException("Cannot load CG location");
        }
        catch { Release(); throw; }
    }

    private static bool AllowManager(MonoBehaviour __instance)
    {
        if (owner == null || !__instance) return true;
        var source = __instance.gameObject.scene;
        return owner.scene.IsValid() ? source.handle != owner.scene.handle :
            source.buildIndex != owner.index || SceneManager.GetActiveScene().buildIndex != 0;
    }

    private void LoadedScene(Scene value, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Additive || value.buildIndex != index || scene.IsValid()) return;
        scene = value;
        try
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!Game) Game = root.GetComponentInChildren<Survival>(true);
                foreach (var behaviour in root.GetComponentsInChildren<Behaviour>(true))
                    if (behaviour && !behaviour.TryCast<Light>() && !behaviour.TryCast<Animator>() &&
                        !behaviour.TryCast<Terrain>() && !(navigation && behaviour.TryCast<AstarPath>()))
                        behaviour.enabled = false;
                foreach (var audio in root.GetComponentsInChildren<AudioSource>(true)) audio.Stop();
                foreach (var animator in root.GetComponentsInChildren<Animator>(true)) animator.fireEvents = false;
            }
        }
        catch (Exception e) { error = e; }
    }

    internal bool Ready()
    {
        if (loading != null && !loading.isDone) return false;
        if (error != null) throw new InvalidOperationException("CG location setup failed", error);
        if (!Game || (owner == this && (BoltNetwork.IsRunning || SceneManager.GetActiveScene().buildIndex != 0)))
            throw new InvalidOperationException("Lost CG location");
        return true;
    }

    // The user may close the page before activation. Retain ownership until
    // Unity completes the unload, even when the page no longer ticks.
    internal static void Poll()
    {
        if (owner is not { closed: true } current || current.loading is { isDone: false }) return;
        if (current.unloading != null)
        {
            if (current.unloading.isDone) current.Release();
            return;
        }
        // Never infer ownership from a build index. A subsequent match can load
        // the same map with a different handle during menu teardown.
        if (!current.scene.IsValid() || !current.scene.isLoaded ||
            SceneManager.GetActiveScene().handle == current.scene.handle)
        {
            current.Release();
            return;
        }
        current.unloading = SceneManager.UnloadSceneAsync(current.scene);
    }

    private void Release()
    {
        if (loaded != null) SceneManager.sceneLoaded = Delegate.Remove(SceneManager.sceneLoaded, loaded)?.Cast<Loaded>();
        hooks.UnpatchSelf();
        owner = null;
    }

    public void Dispose()
    {
        closed = true;
        Poll();
    }
}
