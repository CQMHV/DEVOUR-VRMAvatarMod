// SPDX-License-Identifier: AGPL-3.0-only
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using Photon.Bolt.Internal;
using UdpKit;
using UdpKit.Platform.Photon;
using UnityEngine;
using Properties = ExitGames.Client.Photon.Hashtable;

namespace Devour.VRMAvatarMod.Multiplayer;

internal static class BoltChannel
{
    private const string Key = "devour.vrm.channel";
    private static readonly Harmony Hooks = new(ModInfo.Id);
    private static UdpChannelName channel;
    private static AvatarProtocol sync;
    private static string scope;
    private static float retry;
    private static bool warned;

    public static void Install()
    {
        try
        {
            void After(string method, string callback)
            {
                var target = AccessTools.Method(typeof(GlobalEventListenerBase), method);
                if (target == null) throw new MissingMethodException(method);
                Hooks.Patch(target, postfix: new HarmonyMethod(typeof(BoltChannel), callback));
            }
            After("StreamDataReceivedInvoke", nameof(Received));
            After("DisconnectedInvoke", nameof(Disconnected));
            After("BoltShutdownBeginInvoke", nameof(Reset));
            After("BoltStartBeginInvoke", nameof(Start));
        }
        catch (Exception error) { Warn(error); Uninstall(); }
    }

    public static void Uninstall()
    {
        Reset();
        try { Hooks.UnpatchSelf(); }
        catch (Exception error) { Warn(error); }
    }

    private static void Warn(Exception error)
    {
        if (!warned) Plugin.Logger.LogWarning($"[Sync] Bolt unavailable: {error.GetType().Name}");
        warned = true;
    }

    private static void Reset()
    {
        channel = null;
        sync = null;
        scope = null;
        retry = 0;
        warned = false;
    }

    // Append after all stock listeners, before Bolt leaves its channel registration phase.
    private static void Start()
    {
        Reset();
        try
        {
            channel = BoltNetwork.CreateStreamChannel(AvatarProtocol.Channel, UdpChannelMode.Reliable, 1);
        }
        catch (Exception error) { Warn(error); }
    }

    internal static AvatarProtocol Lobby(bool active)
    {
        try
        {
            sync?.LobbyTick(active, Time.unscaledTime, SendGrip);
            return active ? sync : null;
        }
        catch (Exception error) { Warn(error); return null; }
    }

    internal static void SendGrip(nint destination, uint connectionId, byte[] frame)
    {
        if (sync == null || channel == null || !BoltNetwork.IsRunning) return;
        BoltConnection link;
        if (!sync.Host) link = BoltNetwork.Server;
        else if (!BoltNetwork.FindConnection(connectionId, out link)) return;
        if (link != null && link.Pointer == destination)
            link.StreamBytes(channel, new Il2CppStructArray<byte>(frame));
    }

    private static void Disconnected(BoltConnection __0)
    {
        try
        {
            if (__0 == null || sync == null) return;
            bool left = sync.IsServerLink(__0.Pointer);
            sync.Forget(__0.Pointer);
            if (left) sync = null;
        }
        catch (Exception error) { Warn(error); }
    }

    private static void Received(BoltConnection __0, UdpStreamData __1)
    {
        try
        {
            if (channel == null || __0 == null || __1 == null) return;
            var incoming = __1.Channel;
            if (incoming == null || incoming.Id != channel.Id || incoming.Name != AvatarProtocol.Channel) return;
            if (sync == null) return;
            var data = __1.Data;
            if (data == null || data.Length > AvatarProtocol.MaxBytes) return;
            byte[] copy = new byte[data.Length];
            for (int i = 0; i < copy.Length; i++) copy[i] = data[i];
            sync.Receive(__0.Pointer, copy, Time.unscaledTime, __0.ConnectionId);
        }
        catch (Exception error) { Warn(error); }
    }

    // Photon caches player properties. Scope the capability to this room and master.
    // No model ID goes into Photon properties, lobby listings or game tokens.
    private static AvatarProtocol Discover(float now, string active, Action<nint, byte[]> send)
    {
        if (!BoltNetwork.IsRunning || BoltNetwork.IsSinglePlayer) return null;
        if (channel == null) return null;
        var poller = PhotonPoller._instance;
        var client = poller ? poller.LoadBalancerClient : null;
        if (client == null || !client.InRoom) return sync;
        var room = client.CurrentRoom;
        var local = client.LocalPlayer;
        if (room == null || local == null || string.IsNullOrEmpty(room.Name)) return sync;
        int master = room.MasterClientId;
        bool host = BoltNetwork.IsServer;
        if (master <= 0) return sync;
        string context = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(room.Name + "/" + master)));
        if (scope != context || sync?.Host != host)
        {
            scope = context;
            sync = null;
            retry = 0;
        }
        if (host != (local.ActorNumber == master)) return sync;
        var owner = room.GetPlayer(master, false);
        if (owner == null || owner.IsInactive) return sync;
        string marker = owner.CustomProperties?[Key]?.ToString();
        if (host)
        {
            sync ??= new AvatarProtocol(true, Guid.NewGuid());
            var beacon = AvatarProtocol.Beacon(channel.Id, scope, sync.Session);
            if (marker != beacon && now >= retry)
            {
                retry = now + 5;
                var props = new Properties();
                props[Key] = beacon;
                local.SetCustomProperties(props, null, null);
            }
        }
        else
        {
            var server = BoltNetwork.Server;
            return AvatarProtocol.Connect(sync, marker, channel.Id, scope,
                server?.Pointer ?? IntPtr.Zero, active, now, send);
        }
        return sync;
    }

    public static AvatarProtocol Tick(float now, string active, CharacterLoader[] players, CharacterLoader local, MonsterOutfits outfits)
    {
        try
        {
            var links = new Dictionary<nint, BoltConnection>();
            void Send(nint destination, byte[] frame)
            {
                BoltConnection link = BoltNetwork.IsServer ? links.GetValueOrDefault(destination) : BoltNetwork.Server;
                if (link != null && link.Pointer == destination)
                {
                    link.StreamBytes(channel, new Il2CppStructArray<byte>(frame));
                }
            }
            sync = Discover(now, active, Send);
            if (sync == null) return null;
            if (sync.Host)
            {
                var live = new Dictionary<uint, nint>();
                foreach (var (peer, connectionId) in sync.Subscribers().ToArray())
                {
                    if (BoltNetwork.FindConnection(connectionId, out var link) && link != null)
                    {
                        if (link.Pointer != peer) { sync.Forget(peer); continue; }
                        links.Add(peer, link);
                    }
                    live[connectionId] = peer;
                }

                var actors = new Dictionary<ulong, nint>();
                foreach (var player in players)
                {
                    if (!player || !player.isActiveAndEnabled) continue;
                    var entity = player.entity;
                    if (!entity || !entity.IsAttached) continue;
                    ulong id = entity.NetworkId.PackedValue;
                    if (id == 0) continue;
                    if (player == local || entity.HasControl)
                    {
                        actors[id] = 0;
                        continue;
                    }

                    bool owned = entity.IsOwner;
                    var controller = owned ? entity.Controller : entity.Source;
                    int stateId = owned && controller == null ? player.state?.ConnectionId ?? 0 : 0;
                    nint peer = AvatarProtocol.ResolvePeer(owned && controller == null,
                        controller?.Pointer ?? IntPtr.Zero, stateId, live);
                    if (peer == 0) continue;
                    actors[id] = peer;
                }
                sync.HostTick(links.Keys.ToHashSet(), actors, active, outfits, now, Send);
            }
            return sync;
        }
        catch (Exception error)
        {
            Warn(error);
            return sync;
        }
    }
}
