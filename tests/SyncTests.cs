// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;

internal static class SyncTests
{
    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        const string id = "studio.test";
        var nonce = Guid.NewGuid();
        var beacon = AvatarProtocol.Beacon(5, "room", nonce);
        check(!AvatarProtocol.TryBeacon("6" + beacon[1..], 5, "room", out _), "reject previous protocol");
        var host = new AvatarProtocol(true, nonce);
        var packets = new List<(nint To, byte[] Data)>();
        void Send(nint to, byte[] data) => packets.Add((to, data));
        var connected = new HashSet<nint> { 11, 22, 33 };
        // 11 and 22 are modded clients. 33 is an unmodified client.
        var actors = new Dictionary<ulong, nint> { [101] = 0, [102] = 11, [103] = 22, [104] = 33 };
        void Relay(float now, string choice = id)
        {
            packets.Clear();
            host.HostTick(connected, actors, choice, default, now, Send);
            check(packets.All(p => p.To != 33), "no Bolt payload to stock client");
        }
        foreach (var marker in new[] { null, "", "1", beacon + "x", beacon[..^1],
            AvatarProtocol.Beacon(6, "room", nonce), AvatarProtocol.Beacon(5, "other", nonce),
            AvatarProtocol.Beacon(5, "room", Guid.Empty), "9" + beacon[1..] })
            check(AvatarProtocol.Connect(null, marker, 5, "room", 80, id, 0, Send) == null &&
                packets.Count == 0, "unconfirmed host receives no probes");
        check(AvatarProtocol.TryBeacon(beacon, 5, "room", out var token) && token == nonce, "matching channel and room");
        // Reproduce a subscribed client with no Controller, then an empty scene.
        var room = new AvatarProtocol(true, nonce);
        var guest = new AvatarProtocol(false, nonce);
        guest.ClientTick(80, id, 1, Send);
        check(room.Receive(11, packets.Single().Data, 1, 7), "announcement before spawn");
        var live = room.Subscribers().ToDictionary(x => x.ConnectionId, x => x.Peer);
        check(live.Count == 1 && live[7] == 11, "subscription keeps actual sender");
        var scene = new Dictionary<ulong, nint> { [101] = 0 };
        void Step(float now)
        {
            packets.Clear();
            room.HostTick(live.Values.ToHashSet(), scene, "host.model", default, now, Send);
            check(packets.Count == 1 && packets[0].To == 11 && guest.Receive(80, packets[0].Data, now),
                "only active subscriber receives roster");
        }
        Step(1);
        check(guest.Model(101) == "host.model" && room.MemberCount == 1, "no entity still gets host");
        scene[102] = AvatarProtocol.ResolvePeer(false, 11, 0, live);
        Step(2);
        check(room.Model(102) == id && guest.Model(102) == id, "client source without controller");
        scene.Clear();
        Step(3);
        var waiting = guest.Appearances.Single(p => p.Handle != 0);
        check(waiting.Entity == 0 && waiting.Model == id, "no entity does not mean stock");
        check(room.MemberCount == 1 && guest.ModelCount == 0, "scene unload retains subscription");
        scene[202] = AvatarProtocol.ResolvePeer(true, 0, 7, live);
        Step(4);
        check(guest.Appearances.Single(p => p.Handle == waiting.Handle).Entity == 202, "same room handle across scenes");
        check(room.Model(202) == id && guest.Model(102) == null, "host-owned player uses game connection");
        scene[203] = 11;
        Step(5);
        check(room.ModelCount == 0, "two overlapping entities cannot wear one subscription");
        check(AvatarProtocol.ResolvePeer(false, 33, 7, live) == 0 &&
            AvatarProtocol.ResolvePeer(false, 0, 7, live) == 0, "client state cannot claim another connection");
        check(AvatarProtocol.ResolvePeer(true, 0, -1, live) == 0 &&
            AvatarProtocol.ResolvePeer(true, 0, 9, live) == 0, "unknown owner excluded");
        packets.Clear();
        var offerings = new MonsterOutfits("boss", "enemy", new Dictionary<Target, string>
        {
            [Target.Doll] = MonsterOutfits.Original, [Target.Corpse] = "bone"
        }, "toy");
        check(offerings.ForScene([Target.Doll]).Demon == "" && offerings.Resolve(Target.Doll) == "" &&
            offerings.ForScene([Target.Corpse]).Offering == "" && offerings.Resolve(Target.Corpse) == "bone" &&
            !MonsterOutfits.Individuals.Contains(Target.Offering), "offering isolation");
        var mine = new MonsterOutfits("mine.boss", "mine.demon");
        var theirs = new MonsterOutfits("host.boss", "host.demon");
        var policy = new MonsterPolicy();
        policy.Toggle();
        check(!policy.Personal && policy.Choose(mine, theirs) == mine, "host selects local monsters");
        policy.Observe(80, false, true);
        check(policy.Choose(mine, theirs) == theirs, "guest follows host");
        policy.Toggle();
        policy.Observe(80, false, false);
        policy.Observe(80, true, false);
        check(policy.Choose(mine, theirs) == mine, "personal choice survives scene load");
        policy.Toggle();
        check(policy.Choose(mine, theirs) == theirs, "resume host");
        policy.Toggle();
        policy.Observe(80, false, true);
        check(!policy.Personal, "back to lobby resets selection");
        policy.Toggle();
        policy.Observe(81, false, true);
        check(!policy.Personal, "new server resets override");
        check(policy.Choose(mine, default) == default, "missing roster means stock");
        policy.Toggle();
        check(policy.Choose(default, theirs) == default, "personal stock overrides both");
        var large = "m." + new string('x', 94);
        var serverRoom = new AvatarProtocol(true, nonce);
        var clientRoom = new AvatarProtocol(false, nonce);
        clientRoom.ClientTick(80, large, 1, Send);
        var registration = packets.Single().Data;
        var expandedPeers = new HashSet<nint> { 11, 22, 33, 44, 55, 66, 77 };
        var expandedActors = new Dictionary<ulong, nint>(actors) { [105] = 44, [106] = 55, [107] = 66, [108] = 77 };
        foreach (nint peer in expandedPeers)
            check(serverRoom.Receive(peer, registration, 1), "register max length model");
        check(!serverRoom.Receive(88, registration, 1), "reject ninth participant");
        packets.Clear();
        var all = MonsterOutfits.Individuals.ToDictionary(slot => slot, _ => large);
        serverRoom.HostTick(expandedPeers, expandedActors, large, new(large, large, all, large), 1, Send);
        check(packets.Count == 7 && expandedPeers.SetEquals(packets.Select(p => p.To)), "all seven guests receive roster");
        var full = packets[0].Data;
        var duplicate = full.ToArray();
        Array.Copy(full, 30, duplicate, 30 + 109, 4);
        check(!clientRoom.Receive(80, duplicate, 1), "duplicate room handle rejected");
        Array.Copy(full, 30 + 109, duplicate, 30 + 109, 4);
        Array.Copy(full, 34, duplicate, 34 + 109, 8);
        check(!clientRoom.Receive(80, duplicate, 1), "duplicate entity rejected");
        check(full.Length == AvatarProtocol.MaxBytes && clientRoom.Receive(80, full, 1), "max roster with all overrides");
        check(clientRoom.Monsters.Offering == large && clientRoom.Monsters.Boss == large && clientRoom.Monsters.Demon == large && clientRoom.Monsters.Overrides.Count == all.Count && clientRoom.ModelCount == 8 &&
            expandedActors.Keys.All(entity => clientRoom.Model(entity) == large), "complete eight-player roster");
        packets.Clear();
        foreach (var departed in expandedPeers.Except(connected)) serverRoom.Forget(departed);
        serverRoom.HostTick(connected, actors, large, theirs, 2, Send);
        var change = packets[0].Data;
        check(!clientRoom.Receive(81, change, 2) && !serverRoom.Receive(11, change, 2), "only host selects monsters");
        check(!clientRoom.Receive(80, change[..^1], 2) && clientRoom.Monsters.Boss == large, "atomic monster selection");
        check(clientRoom.Receive(80, change, 2) && clientRoom.Monsters == theirs, "monster-only update sent immediately");
        check(clientRoom.ModelCount == 4 && clientRoom.Model(108) == null, "remove departed players from expanded roster");
        packets.Clear();
        serverRoom.HostTick(connected, actors, large, new("", id), 3, Send);
        check(clientRoom.Receive(80, packets[0].Data, 3) && clientRoom.Monsters == new MonsterOutfits("", id), "independent clear");
        var specific = new MonsterOutfits("host.boss", "host.minion", new Dictionary<Target, string>
        {
            [Target.Kai] = MonsterOutfits.Original, [Target.Ghost] = "town.ghost", [Target.Molly] = "other.map"
        });
        var current = specific.ForScene([Target.Kai, Target.Ghost, Target.Demon]);
        check(current.Overrides.Count == 2 && !current.Overrides.ContainsKey(Target.Molly), "limit overrides to scene");
        packets.Clear();
        serverRoom.HostTick(connected, actors, large, current, 4, Send);
        var frame = packets[0].Data;
        var corrupt = frame.ToArray();
        corrupt[^(2 + "town.ghost".Length)] = (byte)Target.Kai;
        check(!clientRoom.Receive(80, corrupt, 4) && clientRoom.Monsters == new MonsterOutfits("", id), "duplicate slot rejected");
        corrupt[^(2 + "town.ghost".Length)] = 255;
        check(!clientRoom.Receive(80, corrupt, 4) && !clientRoom.Receive(80, frame[..^1], 4), "unknown or incomplete slot");
        check(clientRoom.Receive(80, frame, 4) && clientRoom.Monsters.Resolve(Target.Kai) == "" &&
            clientRoom.Monsters.Resolve(Target.Ghost) == "town.ghost" &&
            clientRoom.Monsters.Resolve(Target.Inmate) == "host.minion" &&
            clientRoom.Monsters.Resolve(Target.Anna) == "host.boss", "per-enemy policy over Bolt");
        check(policy.Choose(specific, current).Resolve(Target.Molly) == "other.map", "personal overrides are independent");
        clientRoom.ClientTick(80, large, 17, Send);
        check(clientRoom.Monsters.Resolve(Target.Ghost) == "town.ghost", "host policy survives an idle room");
        packets.Clear();
        var initial = AvatarProtocol.Connect(null, beacon, 5, "room", 80, id, 0, Send);
        check(initial != null && packets.Count == 1, "supported server gets one opt-in");
        packets.Clear();
        check(AvatarProtocol.Connect(initial, null, 5, "room", 80, id, 10, Send) == initial &&
            packets.Count == 0, "vanished beacon blocks heartbeat");
        check(AvatarProtocol.Connect(initial, beacon, 5, "new-room", 80, id, 11, Send) == null &&
            packets.Count == 0, "cached property from prior room ignored");
        check(AvatarProtocol.Connect(initial, beacon, 6, "room", 80, id, 12, Send) == null &&
            packets.Count == 0, "channel mismatch blocks active connection");
        var a = new AvatarProtocol(false, token);
        var b = new AvatarProtocol(false, token);
        Relay(0);
        check(packets.Count == 0, "no probes to unknown peers");
        a.ClientTick(0, id, 0, Send);
        check(packets.Count == 0, "no server connection");
        a.ClientTick(80, "", 1, Send);
        var hello = packets.Single();
        check(hello.To == 80 && host.Receive(11, hello.Data, 1), "original guest opts in");
        check(host.MemberCount == 1, "guest accepted");
        check(!host.Receive(11, hello.Data, 1), "reject replay");
        check(host.MemberCount == 1, "replay cannot add a peer");
        var otherRoom = new AvatarProtocol(true, Guid.NewGuid());
        check(!otherRoom.Receive(11, hello.Data, 1) && otherRoom.MemberCount == 0, "wrong room stays empty");
        Relay(1);
        var first = packets.Single();
        check(first.To == 11 && a.Receive(80, first.Data, 1), "only subscribed client receives host");
        check(a.ModelCount == 1, "roster size");
        check(a.Model(101) == id && catalog.Find(a.Model(101)) != null, "stock outfit can see host");
        check(new Catalog().Find(a.Model(101)) == null, "missing model stays original");
        check(!a.Receive(81, first.Data, 1) && !host.Receive(22, first.Data, 1), "direction and peer validation");
        Relay(2);
        a.ClientTick(80, "", 2, Send);
        check(packets.Count == 0, "throttle unchanged state");
        b.ClientTick(90, "studio.second", 2, Send);
        byte[] second = packets.Single().Data;
        check(host.Receive(22, second, 2), "late join");
        Relay(2);
        check(packets.Count == 2 && host.Model(103) == "studio.second", "host binds to actual sender");
        check(a.Receive(80, packets.Single(x => x.To == 11).Data, 2) && a.Model(103) == "studio.second", "relay guest to guest");
        check(b.Receive(90, packets.Single(x => x.To == 22).Data, 2) && b.Model(101) == id, "late join receives full state");
        packets.Clear();
        a.ClientTick(80, id, 3, Send);
        var wear = packets.Single().Data;
        check(host.Receive(11, wear, 3), "switch avatar");
        Relay(3);
        check(host.Model(101) == id && host.Model(102) == id && host.Model(104) == null, "same model, independent entities");
        packets.Clear();
        a.ClientTick(80, "", 4, Send);
        check(host.Receive(11, packets.Single().Data, 4) && !host.Receive(11, wear, 4), "unequip wins over old packet");
        Relay(4, "");
        var clear = packets.Single(x => x.To == 22).Data;
        check(b.Receive(90, clear, 4) && b.Model(102) == null && b.Model(101) == null, "atomic clear");
        check(!b.Receive(90, first.Data, 4) && b.Model(101) == null, "out-of-order snapshot");
        check(!new AvatarProtocol(true, Guid.NewGuid()).Receive(11, wear, 1), "other session");
        var invalid = (byte[])wear.Clone();
        invalid[^1] = (byte)'/';
        check(!host.Receive(33, invalid, 5) && !host.Receive(33, [.. wear, 1], 5), "malformed ID and trailing data");
        check(!host.Receive(33, new byte[AvatarProtocol.MaxBytes + 1], 5) && !host.Receive(33, null, 5), "oversize and null");
        check(Enumerable.Range(0, wear.Length).All(n => !host.Receive(33, wear[..n], 5)), "every truncated announcement");
        check(Enumerable.Range(0, clear.Length).All(n => !a.Receive(80, clear[..n], 5)) &&
            a.Model(101) == id, "truncation never partially applies");
        host.Forget(22);
        Relay(5);
        check(host.Model(103) == null && packets.All(p => p.To == 11), "disconnect clears subscription and selection");
        host.Forget(11);
        connected.Remove(11);
        Relay(6);
        connected.Add(11);
        Relay(7);
        check(packets.Count == 0, "connection reuse does not inherit consent");
        packets.Clear();
        var rejoined = new AvatarProtocol(false, token);
        rejoined.ClientTick(91, id, 8, Send);
        check(host.Receive(11, packets.Single().Data, 8), "fresh handshake after reconnect");
        Relay(8);
        check(packets.Count == 1, "rejoin is sent a snapshot");
        Relay(12);
        check(rejoined.Receive(91, packets.Single().Data, 12), "heartbeat repairs dropped snapshot");
        actors.Remove(102);
        actors[122] = 11;
        Relay(13);
        check(host.Model(122) == id && host.Model(102) == null, "new scene changes entity");
        Relay(22);
        check(packets.Count == 1 && host.Model(122) == id, "quiet guest remains subscribed");
        connected.Remove(11);
        Relay(120);
        check(host.Model(122) == id && packets.Count == 0, "temporary lookup failure suspends only delivery");
        connected.Add(11);
        Relay(121);
        check(packets.Count == 1 && rejoined.Receive(91, packets.Single().Data, 121), "link resumes with complete roster");
        rejoined.ClientTick(91, id, 600, Send);
        check(rejoined.Model(101) == id && rejoined.Model(122) == id, "long host stall preserves both selections");
        rejoined.Forget(91);
        check(!rejoined.Receive(91, first.Data, 27), "disconnect rejects old server");
    }
}
