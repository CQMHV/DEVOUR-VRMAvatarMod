// SPDX-License-Identifier: AGPL-3.0-only
using System.Text;
using Devour.VRMAvatarMod.Models;

namespace Devour.VRMAvatarMod.Multiplayer;

// Only the server advertises capability. The session nonce separates successive rooms;
// it is not a credential. A client packet has no field for claiming a character.
internal sealed partial class AvatarProtocol(bool host, Guid session)
{
    public const string Channel = "Devour.VRM.7";
    // Three category defaults followed by sparse slot/ID pairs. Empty override means stock.
    public static readonly int MaxBytes = 29 + 1 + MaxPlayers * (4 + 8 + 1 + 96) + 3 * (1 + 96) + 1 +
        MonsterOutfits.Individuals.Length * (2 + 96);
    internal const int MaxPlayers = 8;
    private const float Interval = 4;
    private const uint Magic = 0x074D5256;
    private readonly Dictionary<nint, Member> members = new();
    // Room-local handles are never reused, even when Bolt recycles a connection number.
    internal readonly record struct Appearance(uint Handle, ulong Entity, string Model);
    private readonly Dictionary<uint, Appearance> roster = new();
    private uint nextHandle;
    public IEnumerable<Appearance> Appearances => roster.Values;
    private ulong rosterSequence;
    private nint server;
    private byte[] last;
    private float next;
    public MonsterOutfits Monsters { get; private set; }
    public int MemberCount => members.Count;
    public int ModelCount => roster.Values.Count(p => p.Entity != 0 && p.Model.Length != 0);
    public ulong ReceivedRoster { get; private set; }

    public bool Host => host;
    public Guid Session => session;

    private sealed class Member
    {
        public uint ConnectionId;
        public ulong RosterSequence, SpringSequence;
        public uint Handle;
        public string Selection;
        public byte[] Last;
        public float Next;
    }

    public static string Beacon(int channel, string scope, Guid nonce) =>
        FormattableString.Invariant($"7:{channel}:{scope}:{nonce:N}");

    public static bool TryBeacon(string text, int channel, string scope, out Guid nonce)
    {
        nonce = default;
        return text is { Length: >= 32 and <= 128 } && channel >= 0 && !string.IsNullOrEmpty(scope) &&
            Guid.TryParseExact(text[^32..], "N", out nonce) && nonce != Guid.Empty &&
            text == Beacon(channel, scope, nonce);
    }

    public bool IsServerLink(nint peer) => !host && server != 0 && server == peer;

    public static AvatarProtocol Connect(AvatarProtocol current, string marker, int channel, string scope,
        nint server, string active, float now, Action<nint, byte[]> send)
    {
        if (server == 0) return current;
        if (marker == null && current?.IsServerLink(server) == true) return current;
        if (!TryBeacon(marker, channel, scope, out var nonce)) return null;
        var client = current is { Host: false } && current.Session == nonce && current.server == server
            ? current : new AvatarProtocol(false, nonce);
        client.ClientTick(server, active, now, send);
        return client;
    }

    public void Forget(nint peer)
    {
        if (members.Remove(peer, out var member) && host)
        {
            roster.Remove(member.Handle);
            ReceivedRoster++;
        }
        DropSprings(peer);
        if (!host && peer == server)
        {
            server = 0;
            last = null;
            roster.Clear();
            Monsters = default;
        }
    }

    public string Model(ulong entity)
    {
        if (entity != 0)
            foreach (var player in roster.Values)
                if (player.Entity == entity && player.Model.Length != 0) return player.Model;
        return null;
    }

    // Byte lengths are bounded before allocating or looking up a local model.
    private static string ReadId(BinaryReader input)
    {
        int size = input.ReadByte();
        if (size == 0) return "";
        if (size > 96) return null;
        var bytes = input.ReadBytes(size);
        if (bytes.Length != size) return null;
        var id = Encoding.ASCII.GetString(bytes);
        return ModelChecks.IsModelId(id) ? id : null;
    }

    public bool Receive(nint sender, byte[] bytes, float now, uint connectionId = 0)
    {
        if (sender == 0 || (!host && sender != server)) return false;
        if (bytes == null || bytes.Length < 30 || bytes.Length > MaxBytes) return false;
        try
        {
            using var stream = new MemoryStream(bytes, false);
            using var input = new BinaryReader(stream);
            if (input.ReadUInt32() != Magic) return false;
            if (new Guid(input.ReadBytes(16)) != session) return false;
            byte type = input.ReadByte();
            ulong number = input.ReadUInt64();
            members.TryGetValue(sender, out var existing);
            // Roster heartbeats and spring snapshots supersede only their own kind.
            if (number == 0) return false;
            if (type == (host ? 3 : 4))
            {
                if (existing == null || number <= existing.SpringSequence) return false;
                return ReadSprings(input, sender, now, existing, number);
            }
            if (type != (host ? 1 : 2) || (existing != null && number <= existing.RosterSequence)) return false;
            var accepted = existing ?? new Member();
            if (host)
            {
                var id = ReadId(input);
                if (id == null || stream.Position != stream.Length ||
                    (existing == null && members.Count >= MaxPlayers - 1)) return false;
                if (existing == null) accepted.Handle = checked(++nextHandle);
                if (accepted.Selection != id) ReceivedRoster++;
                accepted.Selection = id;
            }
            else
            {
                int count = input.ReadByte();
                if (count is 0 or > MaxPlayers) return false;
                var snapshot = new Dictionary<uint, Appearance>();
                var entities = new HashSet<ulong>();
                for (int i = 0; i < count; i++)
                {
                    uint handle = input.ReadUInt32();
                    ulong entity = input.ReadUInt64();
                    var id = ReadId(input);
                    if (id == null || (entity != 0 && !entities.Add(entity)) ||
                        !snapshot.TryAdd(handle, new(handle, entity, id))) return false;
                }
                if (!snapshot.ContainsKey(0)) return false;
                var boss = ReadId(input);
                var demon = ReadId(input);
                var offering = ReadId(input);
                if (boss == null || demon == null || offering == null) return false;
                int slots = input.ReadByte();
                if (slots > MonsterOutfits.Individuals.Length) return false;
                var overrides = slots == 0 ? null : new Dictionary<Target, string>();
                for (int i = 0; i < slots; i++)
                {
                    var slot = (Target)input.ReadByte();
                    var id = ReadId(input);
                    if (!MonsterOutfits.Individuals.Contains(slot) || id == null ||
                        !overrides.TryAdd(slot, id.Length == 0 ? MonsterOutfits.Original : id)) return false;
                }
                if (stream.Position != stream.Length) return false;
                Monsters = new(boss, demon, overrides, offering);
                roster.Clear();
                foreach (var pair in snapshot) roster.Add(pair.Key, pair.Value);
                ReceivedRoster = number;
            }
            accepted.ConnectionId = connectionId;
            accepted.RosterSequence = number;
            members[sender] = accepted;
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }

    private byte[] Frame(byte type, byte[] payload, ulong number)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Magic);
        writer.Write(session.ToByteArray());
        writer.Write(type);
        writer.Write(number);
        writer.Write(payload);
        return stream.ToArray();
    }

    internal void ClientTick(nint connection, string active, float now, Action<nint, byte[]> send)
    {
        if (host) return;
        if (connection != server) Forget(server);
        server = connection;
        if (server == 0) return;
        byte[] id = Encoding.ASCII.GetBytes(ModelChecks.IsModelId(active) ? active : "");
        if (last != null && last.AsSpan().SequenceEqual(id) && now < next) return;
        send(server, Frame(1, [(byte)id.Length, .. id], ++rosterSequence));
        last = id;
        next = now + Interval;
    }

    // Subscriptions come from validated Bolt messages, independent of the scene's avatars.
    public IEnumerable<(nint Peer, uint ConnectionId)> Subscribers()
    {
        foreach (var (peer, member) in members)
            yield return (peer, member.ConnectionId);
    }

    // Only the host may associate entities with subscribers. For a client-owned
    // entity trust Bolt's source, never a replicated connection ID supplied by a client.
    public static nint ResolvePeer(bool hostOwned, nint source, int stateId,
        IReadOnlyDictionary<uint, nint> live)
    {
        if (!hostOwned) return source != 0 && live.Values.Contains(source) ? source : 0;
        return stateId > 0 ? live.GetValueOrDefault((uint)stateId) : 0;
    }

    // Zero is reserved for the local host. Ambiguous scene transitions stay unbound.
    public void HostTick(IReadOnlySet<nint> connected, IReadOnlyDictionary<ulong, nint> actors,
        string active, MonsterOutfits outfits, float now, Action<nint, byte[]> send)
    {
        if (!host) return;
        // A missed lookup only suspends delivery. DisconnectedInvoke owns removal.
        void Assign(uint handle, nint peer, string selection)
        {
            ulong entity = 0;
            foreach (var pair in actors)
            {
                if (pair.Value != peer || pair.Key == 0) continue;
                if (entity != 0) { entity = 0; break; }
                entity = pair.Key;
            }
            roster[handle] = new(handle, entity, ModelChecks.IsModelId(selection) ? selection : "");
        }
        Assign(0, 0, active);
        foreach (var (peer, member) in members) Assign(member.Handle, peer, member.Selection);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)roster.Count);
        foreach (var player in roster.Values.OrderBy(p => p.Handle))
        {
            writer.Write(player.Handle);
            writer.Write(player.Entity);
            writer.Write((byte)player.Model.Length);
            writer.Write(Encoding.ASCII.GetBytes(player.Model));
        }
        Monsters = outfits;
        foreach (string choice in new[] { outfits.Boss, outfits.Demon, outfits.Offering })
        {
            string id = ModelChecks.IsModelId(choice) ? choice : "";
            writer.Write((byte)id.Length);
            writer.Write(Encoding.ASCII.GetBytes(id));
        }
        var overrides = MonsterOutfits.Individuals.Where(slot =>
            !string.IsNullOrEmpty(outfits.Overrides?.GetValueOrDefault(slot))).ToArray();
        writer.Write((byte)overrides.Length);
        foreach (var slot in overrides)
        {
            writer.Write((byte)slot);
            string id = outfits.Overrides[slot];
            if (!ModelChecks.IsModelId(id)) id = "";
            writer.Write((byte)id.Length);
            writer.Write(Encoding.ASCII.GetBytes(id));
        }
        byte[] payload = stream.ToArray();
        foreach (var (key, member) in members)
        {
            if (!connected.Contains(key)) { member.Last = null; continue; }
            if (member.Last != null && member.Last.AsSpan().SequenceEqual(payload) && now < member.Next) continue;
            send(key, Frame(2, payload, ++rosterSequence));
            member.Last = payload;
            member.Next = now + Interval;
        }
    }
}
