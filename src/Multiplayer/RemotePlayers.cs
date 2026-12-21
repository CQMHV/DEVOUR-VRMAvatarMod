// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Multiplayer;

internal sealed class RemotePlayers : IDisposable
{
    private readonly Dictionary<ulong, Peer> peers = new();
    private AvatarProtocol room;
    public MonsterOutfits Monsters => room?.Monsters ?? default;
    private float nextPoll;
    private bool warned;

    public void Tick(Catalog catalog, string active, CharacterLoader local, MonsterOutfits outfits)
    {
        float now = Time.unscaledTime;
        if (now < nextPoll) return;
        nextPoll = now + .75f;
        try
        {
            var players = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer
                ? Object.FindObjectsOfType<CharacterLoader>().ToArray() : Array.Empty<CharacterLoader>();
            var sync = BoltChannel.Tick(now, active, players, local, outfits);
            if (sync != room)
            {
                Dispose();
                room = sync;
            }
            if (sync == null) return;
            var wanted = new Dictionary<ulong, CharacterLoader>();
            foreach (var loader in players)
            {
                if (!loader || loader == local) continue;
                if (!loader.isActiveAndEnabled || !loader.hasLoadedOutfit ||
                    !loader.behaviour || !loader.behaviour.animator || !loader.hipsTransform ||
                    !loader.entity || !loader.entity.IsAttached) continue;
                if (loader.entity.HasControl) continue;
                ulong id = loader.entity.NetworkId.PackedValue;
                SceneBodies.Remember(loader, catalog.Find(sync.Model(id)));
                if (!wanted.TryAdd(id, loader)) wanted[id] = null;
            }
            foreach (var id in peers.Keys.ToArray())
            {
                if (wanted.TryGetValue(id, out var target) && target &&
                    peers[id].Matches(target, catalog.Find(sync.Model(id)))) continue;
                peers[id].Dispose();
                peers.Remove(id);
            }
            foreach (var (id, target) in wanted)
            {
                if (!target || peers.ContainsKey(id)) continue;
                if (sync.Model(id) is not { } selected) continue;
                if (catalog.Find(selected) is not { } entry) continue;
                peers.Add(id, new Peer(target, entry));
            }
            warned = false;
        }
        catch (Exception error)
        {
            Dispose();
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
        peers.Clear();
        room = null;
    }

    private sealed class Peer(CharacterLoader player, Entry entry) : IDisposable
    {
        private Task<Model> pending = Task.Run(entry.Load);
        private ModelAssets assets;
        private AvatarView view;
        public AvatarView View => view;
        private BindingRetry retry;

        public bool Matches(CharacterLoader target, Entry model) =>
            player && player == target && model == entry &&
            (view == null || (assets.IsUsable && view.Matches(target)));

        public void Animate()
        {
            if (retry?.Waiting == true || pending is { IsCompleted: false }) return;
            try
            {
                if (!player || !player.isActiveAndEnabled || !player.hasLoadedOutfit ||
                    !player.entity || !player.entity.IsAttached || player.entity.HasControl ||
                    !player.behaviour || !player.behaviour.animator)
                {
                    view?.Hide();
                    return;
                }
                if (view == null)
                {
                    if (!player.behaviour.animator.isInitialized || !player.hipsTransform ||
                        player.skinnedMeshRenderers is not { Length: > 0 }) return;
                    if (assets == null)
                    {
                        if (pending == null)
                        {
                            pending = Task.Run(entry.Load);
                            return;
                        }
                        var load = pending;
                        pending = null;
                        assets = new ModelAssets(load.GetAwaiter().GetResult());
                    }
                    view = new AvatarView(player, assets);
                }
                bool show = view.Matches(player) && player.skinnedMeshRenderers.Any(
                    part => part && part.enabled && part.gameObject.activeInHierarchy);
                view.Animate(show);
                if (show) retry = null;
            }
            catch (Exception error)
            {
                view?.Dispose();
                view = null;
                if (assets != null && !assets.IsUsable)
                {
                    assets.Dispose();
                    assets = null;
                }
                (retry ??= new()).Fail("[Sync] Cannot display peer", error);
            }
        }

        public void Dispose()
        {
            if (pending != null)
            {
                _ = pending.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                pending = null;
            }
            view?.Dispose();
            view = null;
            assets?.Dispose();
            assets = null;
        }
    }
}
