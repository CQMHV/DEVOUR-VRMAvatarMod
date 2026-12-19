// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

internal sealed class MonsterViews : IDisposable
{
    private readonly MonsterPolicy policy = new();
    private readonly Group bosses = new("boss"), demons = new("demon");
    private float nextScan, noticeUntil;
    private string notice;
    private bool failed;
    public bool Guest => policy.Guest;
    public bool Personal => policy.Personal;

    public void Toggle()
    {
        if (!Guest) return;
        policy.Toggle();
        nextScan = 0;
        notice = Personal ? "F6   Monster models: mine (this round)" : "F6   Monster models: host";
        noticeUntil = Time.unscaledTime + 3;
    }

    public void DrawNotice()
    {
        if (notice != null && Time.unscaledTime < noticeUntil && Guest)
            GUI.Box(new Rect((Screen.width - 340) / 2f, 40, 340, 30), notice);
    }

    public void Update(Catalog catalog, MonsterOutfits host)
    {
        try
        {
            if (Input.GetKeyDown(KeyCode.F6)) Toggle();
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + .75f;
            bool running = BoltNetwork.IsRunning;
            bool guest = running && !BoltNetwork.IsSinglePlayer && !BoltNetwork.IsServer;
            nint server = guest ? BoltNetwork.Server?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
            var menu = running ? Object.FindObjectOfType<SurvivalLobbyController>() : null;
            bool lobby = menu && menu.m_SurvivalPlayer;
            var match = running && !lobby ? Object.FindObjectOfType<Survival>() : null;
            bool previous = Personal;
            policy.Observe(server, match, lobby);
            if (previous != Personal) notice = null;
            if (!match || match.m_endingPlaying || (guest && server == 0))
            {
                Dispose();
                return;
            }
            var choice = policy.Choose(Plugin.Monsters, host);
            var bossModel = catalog.Find(choice.Boss);
            var demonModel = catalog.Find(choice.Demon);
            bosses.Set(bossModel);
            demons.Set(demonModel);
            if (bosses.Ready)
            {
                foreach (var boss in Object.FindObjectsOfType<SurvivalAzazelBehaviour>())
                    if (boss && boss.isActiveAndEnabled)
                        bosses.Track(boss, boss.animator, boss.bodyRenderers, boss.eyesRenderers);
                bosses.Sweep();
            }
            if (demons.Ready)
            {
                foreach (var demon in Object.FindObjectsOfType<SurvivalDemonBehaviour>())
                    if (demon && demon.isActiveAndEnabled)
                        demons.Track(demon, demon.animator, demon.bodyRenderers, demon.eyesRenderers,
                            demon.horn1Renderer, demon.horn2Renderer);
                demons.Sweep();
            }
            failed = false;
        }
        catch (Exception e)
        {
            Dispose();
            if (!failed) Plugin.Logger.LogWarning("[Monster] Scan failed: " + e.GetType().Name);
            failed = true;
            nextScan = Time.unscaledTime + 5;
        }
    }

    public void Animate()
    {
        bosses.Animate();
        demons.Animate();
    }

    public void Dispose()
    {
        bosses.Dispose();
        demons.Dispose();
    }

    // One asset set per category. Each live animator has independent pose handles.
    private sealed class Group(string kind) : IDisposable
    {
        private readonly Dictionary<int, Binding> bindings = new();
        private readonly HashSet<int> seen = new(), rejected = new();
        private Entry entry;
        private Task<Model> pending;
        private ModelAssets assets;
        public bool Ready => assets != null;

        public void Set(Entry model)
        {
            if (model != entry)
            {
                Dispose();
                entry = model;
                if (entry != null) pending = Task.Run(entry.Load);
            }
            if (pending is not { IsCompleted: true } load) return;
            pending = null;
            try { assets = new ModelAssets(load.GetAwaiter().GetResult()); }
            catch (Exception e) { Plugin.Logger.LogWarning($"[Monster] {kind} load failed: {e.GetType().Name}"); }
        }

        public void Track(Behaviour enemy, Animator rig, IEnumerable<SkinnedMeshRenderer> body,
            IEnumerable<SkinnedMeshRenderer> eyes, params Renderer[] extras)
        {
            if (!rig || !rig.avatar || !rig.isActiveAndEnabled || body == null) return;
            int key = rig.GetInstanceID();
            if (!rig.isHuman) return;
            if (rejected.Contains(key) || !seen.Add(key)) return;
            try
            {
                if (bindings.TryGetValue(key, out var old))
                {
                    if (old.Rig == rig && old.Avatar == rig.avatar && old.Parts.Any(x => x)) return;
                    old.View.Dispose();
                    bindings.Remove(key);
                }
                var parts = body.Where(x => x && x.sharedMesh).ToArray();
                if (parts.Length == 0) return;
                var skins = parts.Concat(eyes ?? Array.Empty<SkinnedMeshRenderer>()).Distinct().ToArray();
                var view = new AvatarView(rig, skins, assets, sceneBody: true, accessories: extras);
                bindings.Add(key, new(enemy, rig, rig.avatar, parts, view));
            }
            catch (Exception e) { Reject(key, e); }
        }

        private void Reject(int key, Exception e)
        {
            if (rejected.Add(key)) Plugin.Logger.LogWarning($"[Monster] {kind} skipped: {e.GetType().Name}");
        }

        public void Sweep()
        {
            foreach (var key in bindings.Keys.Where(x => !seen.Contains(x)).ToArray())
            {
                bindings[key].View.Dispose();
                bindings.Remove(key);
            }
            seen.Clear();
        }

        public void Animate()
        {
            foreach (var (key, item) in bindings)
            {
                if (rejected.Contains(key)) continue;
                try
                {
                    bool show = item.Enemy && item.Enemy.isActiveAndEnabled && item.Rig && item.Rig.isActiveAndEnabled &&
                        item.Parts.Any(x => x && x.enabled && x.gameObject.activeInHierarchy);
                    item.View.Animate(show);
                }
                catch (Exception e)
                {
                    item.View.Dispose();
                    Reject(key, e);
                }
            }
        }

        public void Dispose()
        {
            foreach (var item in bindings.Values) item.View.Dispose();
            bindings.Clear();
            rejected.Clear();
            seen.Clear();
            assets?.Dispose();
            assets = null;
            if (pending != null)
                _ = pending.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            pending = null;
            entry = null;
        }

        private sealed record Binding(Behaviour Enemy, Animator Rig, Avatar Avatar,
            SkinnedMeshRenderer[] Parts, AvatarView View);
    }
}
