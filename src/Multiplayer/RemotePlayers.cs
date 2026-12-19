// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using Photon.Bolt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Multiplayer;

internal sealed class RemotePlayers : IDisposable
{
    private readonly RoomSync sync = new();
    private readonly Dictionary<ulong, Peer> peers = new();
    private ulong lobby;
    private float nextPoll;
    private bool warned;

    public void Tick(Func<IRoom> current, Catalog catalog, string active, CharacterLoader local)
    {
        float now = Time.unscaledTime;
        if (now < nextPoll) return;
        nextPoll = now + .75f;
        try
        {
            var room = BoltNetwork.IsRunning && !BoltNetwork.IsSinglePlayer ? current() : null;
            if (!sync.Poll(room, active, now))
            {
                Dispose();
                return;
            }
            if (room.Lobby != lobby)
            {
                Dispose();
                lobby = room.Lobby;
                Plugin.Logger.LogInfo("[Sync] Joined Steam lobby.");
            }
            var wanted = new Dictionary<ulong, CharacterLoader>();
            foreach (var loader in Object.FindObjectsOfType<CharacterLoader>())
            {
                if (!loader || loader == local || !loader.isActiveAndEnabled || !loader.hasLoadedOutfit ||
                    !loader.behaviour || !loader.behaviour.animator || !loader.hipsTransform ||
                    !loader.entity || !loader.entity.IsAttached || loader.entity.HasControl) continue;
                var identity = loader.steamInventoryPlayer;
                if (identity != null)
                    sync.Map(wanted, identity.SteamId, identity.ConnectionId, loader.state.ConnectionId, loader);
            }
            foreach (var id in peers.Keys.ToArray())
            {
                if (wanted.TryGetValue(id, out var target) && target &&
                    peers[id].Matches(target, sync.Resolve(id, catalog))) continue;
                peers[id].Dispose();
                peers.Remove(id);
                Plugin.Logger.LogInfo("[Sync] Removed peer avatar.");
            }
            foreach (var (id, target) in wanted)
            {
                if (!target || peers.ContainsKey(id) || sync.Resolve(id, catalog) is not { } entry) continue;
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

    public void Animate()
    {
        foreach (var peer in peers.Values) peer.Animate();
    }

    public void Dispose()
    {
        foreach (var peer in peers.Values) peer.Dispose();
        peers.Clear();
        lobby = 0;
    }

    private sealed class Peer(CharacterLoader player, Entry entry) : IDisposable
    {
        private Task<Model> pending = Task.Run(entry.Load);
        private ModelAssets assets;
        private AvatarView view;
        private bool failed;

        public bool Matches(CharacterLoader target, Entry model) =>
            player && player == target && model == entry &&
            (view == null || (assets.IsUsable && view.Matches(target)));

        public void Animate()
        {
            if (failed || pending is { IsCompleted: false }) return;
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
                    assets = new ModelAssets(pending.GetAwaiter().GetResult());
                    pending = null;
                    view = new AvatarView(player, assets);
                    Plugin.Logger.LogInfo("[Sync] Bound peer avatar.");
                }
                view.Animate(view.Matches(player) && player.skinnedMeshRenderers.Any(
                    part => part && part.enabled && part.gameObject.activeInHierarchy));
            }
            catch (Exception error)
            {
                failed = true;
                Dispose();
                Plugin.Logger.LogWarning("[Sync] Cannot display peer: " + error.GetType().Name);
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
