// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Multiplayer;

internal sealed class RemotePlayers : IDisposable
{
    private readonly Dictionary<ulong, Peer> peers = new();
    private readonly Dictionary<Entry, SharedModel> models = new();
    private readonly Dictionary<uint, (int Connection, string Player)> identities = new();
    private string advertised;
    private string lastStatus;
    private ulong roster;
    private int scene;
    private AvatarProtocol room;
    public MonsterOutfits Monsters => room?.Monsters ?? default;
    private float nextPoll;
    private bool warned;

    public void Tick(Catalog catalog, string active, CharacterLoader local, MonsterOutfits outfits)
    {
        float now = Time.unscaledTime;
        int current = SceneManager.GetActiveScene().handle;
        if (now < nextPoll && active == advertised && scene == current && roster == (room?.ReceivedRoster ?? 0)) return;
        advertised = active;
        scene = current;
        nextPoll = now + .75f;
        try
        {
            var players = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer
                ? Object.FindObjectsOfType<CharacterLoader>().ToArray() : Array.Empty<CharacterLoader>();
            var sync = BoltChannel.Tick(now, active, players, local, outfits);
            if (sync != room)
            {
                Plugin.Logger.LogInfo($"[Sync] t={now:F1} room={(sync == null ? "left" : sync.Host ? "host" : "guest")}");
                Dispose();
                room = sync;
            }
            roster = sync?.ReceivedRoster ?? 0;
            if (sync == null) return;
            Reconcile(sync, players, local, catalog);
            var status = $"scene={scene} roster=" + string.Join(",", sync.Appearances.Select(a =>
                $"{a.Handle}@{a.Entity}:{(a.Model.Length == 0 ? "stock" : catalog.Has(a.Model) ? "vrm" : "missing")}")) +
                " bound=" + string.Join(",", peers.Where(p => p.Value.View != null).Select(p => p.Key));
            if (status != lastStatus) Plugin.Logger.LogInfo($"[Sync] t={now:F1} {status}");
            lastStatus = status;
            warned = false;
        }
        catch (Exception error)
        {
            if (!warned) Plugin.Logger.LogWarning("[Sync] Room unavailable: " + error.GetType().Name);
            warned = true;
        }
    }

    public void CollectLobbyViews(List<AvatarView> views)
    {
        foreach (var peer in peers.Values)
            if (peer.View != null) views.Add(peer.View);
    }

    public void Animate()
    {
        foreach (var peer in peers.Values) peer.Animate();
    }

    public void Dispose()
    {
        foreach (var peer in peers.Values) peer.Dispose();
        foreach (var model in models.Values) model.Dispose();
        models.Clear();
        identities.Clear();
        lastStatus = null;
        peers.Clear();
        room = null;
    }

    // Only a host-confirmed entity may teach a room handle its local game identity.
    // Keep these fields local. A connection number by itself may be recycled.
    private void Reconcile(AvatarProtocol sync, CharacterLoader[] players, CharacterLoader local, Catalog catalog)
    {
        var byEntity = new Dictionary<ulong, CharacterLoader>();
        var byIdentity = new Dictionary<(int, string), CharacterLoader>();
        foreach (var loader in players)
        {
            if (!loader || loader == local || !loader.entity || !loader.entity.IsAttached || loader.entity.HasControl) continue;
            ulong entity = loader.entity.NetworkId.PackedValue;
            if (entity == 0) continue;
            if (!byEntity.TryAdd(entity, loader)) byEntity[entity] = null;
            if (loader.state is not { } state || string.IsNullOrEmpty(state.PlayerId)) continue;
            var key = (state.ConnectionId, state.PlayerId);
            if (!byIdentity.TryAdd(key, loader)) byIdentity[key] = null;
        }
        var handles = sync.Appearances.Select(a => a.Handle).ToHashSet();
        foreach (var key in identities.Keys.Where(k => !handles.Contains(k)).ToArray()) identities.Remove(key);
        var confirmed = sync.Appearances.Where(a => a.Entity != 0).Select(a => a.Entity).ToHashSet();
        var used = new HashSet<Entry>();
        var wanted = new Dictionary<ulong, (CharacterLoader Player, Entry Model)>();
        foreach (var appearance in sync.Appearances)
        {
            var entry = catalog.Find(appearance.Model);
            if (entry != null) used.Add(entry);
            ulong id = appearance.Entity;
            if (byEntity.TryGetValue(id, out var loader))
            {
                if (!loader) continue;
                if (loader.state is { } state && !string.IsNullOrEmpty(state.PlayerId))
                    identities[appearance.Handle] = (state.ConnectionId, state.PlayerId);
            }
            else
            {
                if (!identities.TryGetValue(appearance.Handle, out var identity) ||
                    !byIdentity.TryGetValue(identity, out loader) || !loader) continue;
                id = loader.entity.NetworkId.PackedValue;
                if (confirmed.Contains(id) || byEntity[id] != loader) continue;
            }
            if (!wanted.TryAdd(id, (loader, entry))) wanted[id] = default;
        }
        foreach (var id in peers.Keys.ToArray())
        {
            if (wanted.TryGetValue(id, out var pair) && peers[id].Matches(pair.Player, pair.Model)) continue;
            peers[id].Dispose();
            peers.Remove(id);
        }
        foreach (var key in models.Keys.Where(k => !used.Contains(k)).ToArray())
        {
            models[key].Dispose();
            models.Remove(key);
        }
        foreach (var (id, (loader, entry)) in wanted)
        {
            if (!loader) continue;
            if (loader.isActiveAndEnabled && loader.hasLoadedOutfit && loader.behaviour && loader.hipsTransform)
                SceneBodies.Remember(loader, entry);
            if (entry == null || peers.ContainsKey(id)) continue;
            if (!models.TryGetValue(entry, out var model)) models.Add(entry, model = new SharedModel(entry));
            peers.Add(id, new Peer(loader, id, model));
        }
    }

    // IO and Unity assets belong to an appearance, not to a particular scene or renderer.
    private sealed class SharedModel(Entry entry) : IDisposable
    {
        public Entry Entry => entry;
        private Task<Model> pending = Task.Run(entry.Load);
        private ModelAssets assets;
        public bool Usable => assets != null && assets.IsUsable;
        public ModelAssets Acquire()
        {
            if (Usable) return assets;
            assets?.Dispose();
            assets = null;
            pending ??= Task.Run(entry.Load);
            if (!pending.IsCompleted) return null;
            var load = pending;
            pending = null;
            return assets = new ModelAssets(load.GetAwaiter().GetResult());
        }

        public void Dispose()
        {
            if (pending != null)
                _ = pending.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            assets?.Dispose();
        }
    }

    private sealed class Peer(CharacterLoader player, ulong entityId, SharedModel model) : IDisposable
    {
        private AvatarView view;
        public AvatarView View => view;
        private BindingRetry retry;
        private ModelAssets bound;

        public bool Matches(CharacterLoader target, Entry entry) =>
            player && player == target && model.Entry == entry && (view == null || bound.IsUsable);

        public void Animate()
        {
            if (retry?.Waiting == true) return;
            try
            {
                if (!player || !player.isActiveAndEnabled ||
                    !player.entity || !player.entity.IsAttached || player.entity.HasControl ||
                    player.entity.NetworkId.PackedValue != entityId ||
                    !player.behaviour || !player.behaviour.animator || !player.hipsTransform)
                {
                    view?.Hide();
                    return;
                }
                if (!player.hasLoadedOutfit)
                {
                    // Keep animating only the already confirmed rig while the lobby reloads its outfit.
                    if (view != null) view.Animate(view.SameRig(player) && HasVisibleSkin(), refreshingOutfit: true);
                    return;
                }
                if (view != null && (!bound.IsUsable || !view.Matches(player)))
                {
                    view.Dispose();
                    view = null;
                }
                if (view == null)
                {
                    if (!player.behaviour.animator.isInitialized || !player.hipsTransform ||
                        player.skinnedMeshRenderers is not { Length: > 0 }) return;
                    bound = model.Acquire();
                    if (bound == null) return;
                    view = new AvatarView(player, bound);
                }
                bool show = HasVisibleSkin();
                view.Animate(show);
                if (show) retry = null;
            }
            catch (Exception error)
            {
                view?.Dispose();
                view = null;
                (retry ??= new()).Fail("[Sync] Cannot display peer", error);
            }
        }

        private bool HasVisibleSkin() => player.skinnedMeshRenderers is { Length: > 0 } skins &&
            skins.Any(part => part && part.enabled && part.gameObject.activeInHierarchy);

        public void Dispose() => view?.Dispose();
    }
}
