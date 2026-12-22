// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using UnityEngine;
using XY = System.Numerics.Vector2;

namespace Devour.VRMAvatarMod.Rendering;

// A pointer belongs to one presentation surface. Never attach handles to shared model assets.
internal sealed class SpringPointer
{
    private sealed record Handle(SpringPlayer Owner, SpringPull Pull);
    private readonly List<Handle> holds = new();
    private readonly List<SpringPlayer> players = new();
    private readonly List<Handle> replicas = new();
    private readonly Dictionary<(SpringPlayer, int), Handle> previous = new();
    private AvatarProtocol room;
    private Handle drag;
    private Vector3 offset;
    private Camera camera;
    private Rect area;
    private bool consumed;

    public void Clear()
    {
        holds.Clear();
        players.Clear();
        previous.Clear();
        replicas.Clear();
        room = null;
        camera = null;
        drag = null;
        consumed = false;
    }

    public void Add(SpringPlayer player)
    {
        if (player != null) players.Add(player);
    }

    private Vector3 Project(Vector3 world)
    {
        var v = camera.WorldToViewportPoint(world);
        return new Vector3(area.xMin + area.width * v.x, area.yMin + area.height * v.y, v.z);
    }

    private void Pick(Vector2 mouse)
    {
        float radius = Math.Clamp(area.height * .016f, 7, 18);
        float best = radius * radius, depth = float.PositiveInfinity;
        SpringPlayer selected = null;
        int index = -1;
        Vector3 tip = default;
        var point = new XY(mouse.x, mouse.y);
        void Test(SpringPlayer player, int i)
        {
            var b = Project(player.Tail(i));
            if (b.z <= camera.nearClipPlane || b.z > camera.farClipPlane) return;
            var a = Project(player.Head(i));
            if (a.z <= camera.nearClipPlane) return;
            float distance = SpringPull.DistanceSquared(point, new(a.x, a.y), new(b.x, b.y));
            if (distance > best || (distance == best && b.z >= depth)) return;
            best = distance;
            depth = b.z;
            selected = player;
            index = i;
            tip = b;
        }
        // A pin must remain selectable even among overlapping hair strands.
        foreach (var h in holds) Test(h.Owner, h.Pull.Path[^1]);
        if (selected == null)
            foreach (var player in players)
                for (int i = 0; i < player.Count; i++) Test(player, i);
        if (selected == null) return;
        var pull = selected.Grab(index);
        if (room != null && !room.CanGrab(selected.Entity, selected.ModelId, pull.Path[0])) return;
        for (int i = holds.Count - 1; i >= 0; i--)
            if (holds[i].Owner == selected && holds[i].Pull.Path[0] == pull.Path[0]) holds.RemoveAt(i);
        drag = new Handle(selected, pull);
        holds.Add(drag);
        offset = new Vector3(tip.x - mouse.x, tip.y - mouse.y, tip.z);
        consumed = true;
    }

    // Keep the live pointer in control while the room reconciles completed actions.
    private void Reconcile(AvatarProtocol shared)
    {
        if (room != shared)
        {
            holds.Clear();
            drag = null;
            room = shared;
        }
        if (room == null) return;
        replicas.Clear();
        foreach (var old in holds) previous[(old.Owner, old.Pull.Path[^1])] = old;
        foreach (var g in room.Grips)
        {
            foreach (var player in players)
            {
                if (player.Entity != g.Entity || player.ModelId != g.Model || g.Tip >= player.Count) continue;
                if (drag?.Owner == player && drag.Pull.Path[0] == g.Root) break;
                bool reused = previous.TryGetValue((player, g.Tip), out var h);
                h ??= new Handle(player, player.Grab(g.Tip));
                if (h.Pull.Path[0] != g.Root) break;
                var target = player.World(g.Target);
                h.Pull.Target = g.Action == GripAction.Drag && reused
                    ? System.Numerics.Vector3.Lerp(h.Pull.Target, target, Math.Clamp(Time.unscaledDeltaTime * 28, 0, 1))
                    : target;
                replicas.Add(h);
                break;
            }
        }
        previous.Clear();
        holds.Clear();
        holds.AddRange(replicas);
        if (drag != null) holds.Add(drag);
    }

    public bool Tick(Camera source, Rect viewport, bool blocked, AvatarProtocol shared = null)
    {
        if (!source || players.Count == 0 || viewport.width <= 0 || viewport.height <= 0)
        {
            Clear();
            return false;
        }
        if (source != camera)
        {
            holds.Clear();
            drag = null;
            camera = source;
        }
        area = viewport;
        Reconcile(shared);
        for (int i = holds.Count - 1; i >= 0; i--)
        {
            if (players.Contains(holds[i].Owner)) continue;
            if (drag == holds[i]) drag = null;
            holds.RemoveAt(i);
        }
        var mouse = (Vector2)Input.mousePosition;
        bool left = Application.isFocused && Input.GetMouseButton(0);
        if (!left) consumed = false;
        if (left && Input.GetMouseButtonDown(0) && viewport.Contains(mouse) && !blocked)
            Pick(mouse);
        if (drag != null)
        {
            var p = drag.Pull;
            if (!p.Hold(left, Application.isFocused && Input.GetMouseButtonDown(1))) holds.Remove(drag);
            else
            {
                var world = camera.ViewportToWorldPoint(new Vector3(
                    (mouse.x + offset.x - area.xMin) / area.width,
                    (mouse.y + offset.y - area.yMin) / area.height, offset.z));
                p.Target = new(world.x, world.y, world.z);
            }
            if (room != null)
            {
                var player = drag.Owner;
                var target = player.Local(p.Target);
                if (target.LengthSquared() > 16) target = System.Numerics.Vector3.Normalize(target) * 3.99f;
                var action = p.Pinned ? GripAction.Pin : left ? GripAction.Drag : GripAction.Release;
                room.Submit(new Grip(player.Entity, player.ModelId, (ushort)p.Path[0], (ushort)p.Path[^1],
                    target, action), Time.unscaledTime, BoltChannel.SendGrip);
            }
            if (!left || p.Pinned) drag = null;
        }
        players.Clear();
        return consumed;
    }

    public void Apply()
    {
        foreach (var h in holds) h.Owner.Pull(h.Pull);
    }
}
