// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;
using System.Text;

namespace Devour.VRMAvatarMod.Multiplayer;

internal enum GripAction : byte { Drag, Pin, Release }
internal readonly record struct Grip(ulong Entity, string Model, ushort Root, ushort Tip, Vector3 Target, GripAction Action)
{
    public bool SameChain(Grip other) => Entity == other.Entity && Root == other.Root;
}

// Types 3 and 4 share the room nonce and subscriber list with the avatar roster.
// A client specifies the target, never the sender. Only the host owns the list of active handles.
internal sealed partial class AvatarProtocol
{
    // Eight maximum-length model IDs fit in one Bolt message. The scene
    // limit follows the VRM reader's joint budget, not the message size.
    private const int PerPage = 8, MaxJoints = 4096;
    private sealed class Snapshot(ulong number, int total)
    {
        internal readonly ulong Number = number;
        internal readonly Grip[] Items = new Grip[total];
        internal readonly HashSet<(ulong, ushort)> Chains = new();
        internal int Received;
    }
    private Snapshot incoming;
    private ulong springSequence;
    private const float DragInterval = 1f / 12;
    private readonly List<Grip> grips = new();
    private readonly List<(nint Peer, float Time)> owners = new();
    private bool inLobby, dirty;
    private float nextDrag, nextSnapshot, refresh;
    private readonly List<(Grip Request, float Until)> pending = new();
    private readonly List<Grip> predicted = new();
    public IReadOnlyList<Grip> Grips => pending.Count == 0 ? grips : predicted;

    public bool CanGrab(ulong entity, string model, int root)
    {
        if (!inLobby || model == null || Model(entity) != model) return false;
        foreach (var grip in Grips)
            if (grip.Entity == entity && grip.Root == root) return grip.Action == GripAction.Pin;
        return true;
    }

    // Hold the local result across older in-flight snapshots. The host may
    // reject a contested grab, so a prediction can never persist on its own.
    private void Predict(float now, bool received)
    {
        if (pending.Count == 0) return;
        predicted.Clear();
        predicted.AddRange(grips);
        for (int i = 0; i < pending.Count;)
        {
            var (request, until) = pending[i];
            int index = predicted.FindIndex(request.SameChain);
            bool release = request.Action == GripAction.Release;
            bool confirmed = release ? index < 0 : index >= 0 && predicted[index] == request;
            if (now >= until || !Valid(request) || (received && confirmed))
            {
                pending.RemoveAt(i);
                continue;
            }
            if (release)
            {
                if (index >= 0) predicted.RemoveAt(index);
            }
            else if (index >= 0) predicted[index] = request;
            else predicted.Add(request);
            i++;
        }
    }

    private void DropSprings(nint peer)
    {
        incoming = null;
        pending.Clear();
        for (int i = grips.Count - 1; i >= 0; i--)
            if (!host || owners[i].Peer == peer) RemoveGrip(i);
    }

    private void RemoveGrip(int i)
    {
        grips.RemoveAt(i);
        if (host) owners.RemoveAt(i);
        dirty = true;
    }

    private bool Valid(Grip g) => g.Entity != 0 && g.Model != null && Model(g.Entity) == g.Model &&
        g.Root <= g.Tip && g.Tip < MaxJoints && g.Action <= GripAction.Release && g.Target.LengthSquared() <= 16;

    private void Accept(Grip g, nint peer, float now)
    {
        int index = grips.FindIndex(h => h.SameChain(g));
        if (index >= 0 && owners[index].Peer != peer && grips[index].Action == GripAction.Drag) return;
        if (g.Action == GripAction.Release)
        {
            if (index >= 0) RemoveGrip(index);
            return;
        }
        if (index < 0)
        {
            grips.Add(g);
            owners.Add((peer, now));
        }
        else
        {
            grips[index] = g;
            owners[index] = (peer, now);
        }
        dirty = true;
    }

    private static void WriteGrip(BinaryWriter w, Grip g)
    {
        w.Write(g.Entity);
        w.Write((byte)g.Model.Length);
        w.Write(Encoding.ASCII.GetBytes(g.Model));
        w.Write(g.Root);
        w.Write(g.Tip);
        w.Write(g.Target.X);
        w.Write(g.Target.Y);
        w.Write(g.Target.Z);
        w.Write((byte)g.Action);
    }

    private bool ReadSprings(BinaryReader r, nint peer, float now, Member member, ulong number)
    {
        if (!inLobby) return false;
        int total = host ? 1 : r.ReadUInt16();
        int offset = host ? 0 : r.ReadUInt16();
        if (total > MaxPlayers * MaxJoints || offset % PerPage != 0 ||
            (total == 0 ? offset != 0 : offset >= total)) return false;
        int count = Math.Min(PerPage, total - offset);
        var page = new Grip[count];
        for (int i = 0; i < count; i++)
        {
            var g = new Grip(r.ReadUInt64(), ReadId(r), r.ReadUInt16(), r.ReadUInt16(),
                new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), (GripAction)r.ReadByte());
            if (!Valid(g) || (!host && g.Action == GripAction.Release)) return false;
            for (int j = 0; j < i; j++) if (page[j].SameChain(g)) return false;
            page[i] = g;
        }
        if (r.BaseStream.Position != r.BaseStream.Length) return false;
        if (host) Accept(page[0], peer, now);
        else
        {
            // Keep rendering the previous complete snapshot until all pages
            // arrive. Never combine pages from different lobby ticks.
            if (incoming == null || number > incoming.Number) incoming = new(number, total);
            if (incoming.Number != number || incoming.Items.Length != total ||
                count > 0 && incoming.Items[offset].Entity != 0) return false;
            foreach (var g in page)
                if (incoming.Chains.Contains((g.Entity, g.Root))) return false;
            foreach (var g in page) incoming.Chains.Add((g.Entity, g.Root));
            page.CopyTo(incoming.Items, offset);
            incoming.Received += count;
            if (incoming.Received < total) return true;
            var complete = incoming.Items;
            incoming = null;
            if (!Array.TrueForAll(complete, Valid)) return false;
            grips.Clear();
            grips.AddRange(complete);
            Predict(now, true);
            refresh = now + 5;
        }
        member.SpringSequence = number;
        return true;
    }

    public void Submit(Grip g, float now, Action<nint, uint, byte[]> send)
    {
        if (!inLobby || !Valid(g) || (g.Action == GripAction.Drag && now < nextDrag)) return;
        nextDrag = g.Action == GripAction.Drag ? now + DragInterval : 0;
        if (host) { Accept(g, 0, now); return; }
        if (server == 0 || !members.ContainsKey(server)) return;
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        WriteGrip(writer, g);
        pending.RemoveAll(p => p.Request.SameChain(g));
        if (g.Action != GripAction.Drag)
            pending.Add((g, now + 1.5f));
        Predict(now, false);
        send(server, 0, Frame(3, bytes.ToArray(), ++springSequence));
    }

    public void LobbyTick(bool active, float now, Action<nint, uint, byte[]> send)
    {
        inLobby = active;
        if (!active)
        {
            grips.Clear();
            owners.Clear();
            incoming = null;
            pending.Clear();
            dirty = false;
            nextDrag = nextSnapshot = refresh = 0;
            return;
        }
        for (int i = grips.Count - 1; i >= 0; i--)
            if (!Valid(grips[i]) || (host ? grips[i].Action == GripAction.Drag && now - owners[i].Time > 1.5f : now > refresh))
                RemoveGrip(i);
        if (!host) { Predict(now, false); return; }
        if (now < nextSnapshot || (!dirty && (grips.Count == 0 || now < refresh))) return;
        nextSnapshot = now + DragInterval;
        refresh = now + 1.5f;
        dirty = false;
        if (members.Count == 0) return;
        ulong number = ++springSequence;
        // An empty snapshot is still a message: it releases the last grip.
        for (int offset = 0; offset < Math.Max(1, grips.Count); offset += PerPage)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes);
            writer.Write((ushort)grips.Count);
            writer.Write((ushort)offset);
            int end = Math.Min(offset + PerPage, grips.Count);
            for (int i = offset; i < end; i++) WriteGrip(writer, grips[i]);
            var frame = Frame(4, bytes.ToArray(), number);
            foreach (var (peer, member) in members) send(peer, member.ConnectionId, frame);
        }
    }
}
