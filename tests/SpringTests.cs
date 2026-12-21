// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using System.Numerics;
using Devour.VRMAvatarMod.Rendering;
using Input = UnityEngine.Input;

internal static class SpringTests
{
    public static void Run(Action<bool, string> check)
    {
        SpringSegment Bone(int a, int b) => new(a, b, -1, 0, 1, .4f, default, []);
        var pull = new SpringPull([Bone(0, 2), Bone(1, 4), Bone(2, 7)], 2);
        check(pull.Path.SequenceEqual(new[] { 0, 2 }), "follow one interleaved strand");
        pull.Lengths[0] = pull.Lengths[1] = 1;
        pull.Points[1] = Vector3.UnitY;
        pull.Points[2] = Vector3.UnitY * 2;
        pull.Target = new(1, 1, 0);
        pull.Solve();
        check(Vector3.Distance(pull.Points[2], pull.Target) < .001f, "reachable target");
        pull.Target = new(20, 0, 0);
        pull.Solve();
        check(pull.Points[2] == new Vector3(2, 0, 0), "unreachable target preserves length");
        check(!pull.Hold(false, false) && pull.Hold(true, true) && pull.Hold(false, false), "release or pin");
        check(SpringPull.DistanceSquared(new(5, 5), new(2, 4), new(8, 4)) == 1 &&
            SpringPull.DistanceSquared(new(3, 4), default, default) == 25, "screen segment and degenerate hit");
        var constrained = SpringSolver.Constrain(Bone(0, 1) with { Colliders = [0] }, default, Vector3.UnitY,
            1, Vector3.UnitX, 1, [new(new(1, -.05f, 0), new(1, -.05f, 0), .4f)]);
        check(constrained.Y > .1f && Math.Abs(constrained.Length() - 1) < .001f, "held chain respects colliders");

        var pointer = new SpringPointer();
        var camera = new UnityEngine.Camera();
        var near = new SpringPlayer(102, 1);
        var far = new SpringPlayer(103, 2);
        bool Mouse(float x, bool down, bool left, bool pin = false, bool blocked = false, AvatarProtocol shared = null)
        {
            Input.mousePosition = new(x, 170);
            (Input.Down, Input.Left, Input.Pin) = (down, left, pin);
            near.Applied = far.Applied = null;
            pointer.Add(far);
            pointer.Add(near);
            bool captured = pointer.Tick(camera, new(100, 50, 200, 200), blocked, shared);
            pointer.Apply();
            return captured;
        }
        check(!Mouse(125, true, true), "empty area leaves rotation available");
        check(!Mouse(200, true, true, blocked: true), "UI blocks grab");
        check(Mouse(200, true, true) && near.Applied != null && far.Applied == null, "frontmost projected tip");
        Mouse(240, false, true, true);
        Mouse(215, false, false);
        check(near.Applied?.Target == new Vector3(.7f, .6f, 1), "right click pins at original depth");
        Mouse(200, true, true);
        Mouse(200, false, false);
        check(near.Applied == null, "tap pin to release");
        Mouse(200, true, true);
        Mouse(240, false, true, true);
        pointer.Clear();
        Mouse(200, false, false);
        check(near.Applied == null, "no handle across previews");

        var session = Guid.NewGuid();
        var host = new AvatarProtocol(true, session);
        var a = new AvatarProtocol(false, session);
        var b = new AvatarProtocol(false, session);
        float now = 1;
        void Join(AvatarProtocol client, nint peer, string model) =>
            client.ClientTick(99, model, now, (_, frame) => check(host.Receive(peer, frame, now), "subscribe"));
        var players = new Dictionary<ulong, nint> { [100] = 0, [101] = 1, [102] = 2 };
        void Deliver(nint peer, byte[] data)
        {
            check(peer == 1 || peer == 2, "only subscribers");
            check((peer == 1 ? a : b).Receive(99, data, now), "receive host state");
        }
        void Roster() => host.HostTick(new HashSet<nint> { 1, 2, 3 }, players, "host", default, now, Deliver);
        void Relay(nint peer, uint _, byte[] data) => Deliver(peer, data);
        void Tick()
        {
            now += .1f;
            a.LobbyTick(true, now, Relay);
            b.LobbyTick(true, now, Relay);
            host.LobbyTick(true, now, Relay);
        }
        Join(a, 1, "model.a");
        Join(b, 2, "model.b");
        Roster();
        Tick();
        Mouse(200, true, true, shared: host);
        Mouse(240, false, true, true, shared: host);
        Tick();
        check(b.Grips.Single().Entity == 102 && b.Grips[0].Action == GripAction.Pin, "mouse pin reaches target player");
        Mouse(200, false, false, shared: b);
        check(near.Applied?.Target == new Vector3(.7f, .6f, 1) && far.Applied == null, "replica targets matching entity only");
        Mouse(200, true, true, shared: host);
        Mouse(200, false, false, shared: host);
        Tick();
        check(b.Grips.Count == 0, "mouse unpin replicated");
        var g = new Grip(102, "model.b", 1, 3, new(.5f, .3f, -.2f), GripAction.Drag);
        byte[] sent = null;
        void Send(nint peer, uint _, byte[] data)
        {
            sent = data;
            check(peer == 99 && host.Receive(1, data, now), "guest targets teammate");
        }
        a.Submit(g, now, Send);
        check(sent != null && !host.Receive(1, sent, now) && !host.Receive(3, sent, now), "replay and unregistered sender");
        a.Submit(g, now, (_, _, _) => check(false, "drag throttling"));
        Tick();
        check(b.Grips.Single() == g && host.Grips.Single() == g, "target sees drag");
        host.Submit(g with { Target = default }, now, Relay);
        check(host.Grips.Single() == g, "concurrent drag rejected");
        a.Submit(g with { Action = GripAction.Pin }, now, Send);
        Tick();
        check(b.Grips.Single().Action == GripAction.Pin, "pin replicated");
        var pin = sent;
        check(Enumerable.Range(0, pin.Length).All(n => !host.Receive(2, pin[..n], now)), "truncated grip");
        var invalid = (byte[])pin.Clone();
        BitConverter.GetBytes(float.NaN).CopyTo(invalid, invalid.Length - 5);
        check(!host.Receive(2, invalid, now) && !host.Receive(2, [.. pin, 0], now), "reject invalid target and trailing bytes");
        now += 2;
        Tick();
        check(b.Grips.Count == 1, "pin outlives drag timeout");
        var late = new AvatarProtocol(false, session);
        Join(late, 3, "");
        host.HostTick(new HashSet<nint> { 1, 2, 3 }, players, "host", default, now,
            (peer, frame) => { if (peer == 3) late.Receive(99, frame, now); else Deliver(peer, frame); });
        now += 1.6f;
        late.LobbyTick(true, now, Relay);
        host.LobbyTick(true, now, (peer, _, frame) =>
        {
            if (peer == 3) late.Receive(99, frame, now);
            else Deliver(peer, frame);
        });
        check(late.Grips.Single().Action == GripAction.Pin, "late join gets pin without a new drag");
        host.Forget(3);
        b.Submit(g with { Action = GripAction.Release }, now,
            (_, _, data) => check(host.Receive(2, data, now), "peer can unpin"));
        Tick();
        check(a.Grips.Count == 0 && b.Grips.Count == 0, "release reaches everyone");
        a.Submit(g, now, Send);
        now += 2;
        Tick();
        check(host.Grips.Count == 0, "abandoned drag expires");
        a.Submit(g with { Action = GripAction.Pin }, now, Send);
        host.Forget(1);
        Tick();
        check(host.Grips.Count == 0, "disconnect removes pins");
        host.Submit(g with { Action = GripAction.Pin }, now, Relay);
        Tick();
        check(b.Grips.Count == 1, "host pins");
        Join(b, 2, "new.outfit");
        Roster();
        Tick();
        check(host.Grips.Count == 0 && b.Grips.Count == 0, "model switch removes pins");
        host.LobbyTick(false, now, Relay);
        host.Submit(g with { Model = "new.outfit" }, now, Relay);
        check(host.Grips.Count == 0, "no grabs in a match");
    }
}
