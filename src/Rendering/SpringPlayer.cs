// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;
using Point = System.Numerics.Vector3;

namespace Devour.VRMAvatarMod.Rendering;

// One history per player, even if several players share the same ModelAssets.
internal sealed class SpringPlayer
{
    private struct State
    {
        public Transform Head, Parent, Center;
        public Quaternion LocalRotation;
        public Vector3 Axis;
        public float Length;
        public Point Previous, Current;

        public readonly Point World(Point point) => Center ? ToPoint(Center.TransformPoint(ToUnity(point))) : point;
        public readonly Point Store(Point point) => Center ? ToPoint(Center.InverseTransformPoint(ToUnity(point))) : point;
    }

    private readonly SpringRig rig;
    private readonly State[] states;
    private readonly Transform[] nodes;
    private readonly SpringObstacle[] obstacles;
    private readonly float scale;
    private Point?[] goals;
    private Vector3 lastHip;
    private float lastSeconds;

    private static Vector3 ToUnity(Point p) => new(p.X, p.Y, p.Z);
    private static Point ToPoint(Vector3 p) => new(p.x, p.y, p.z);

    public ulong Entity { get; set; }
    public readonly string ModelId;
    private readonly Transform space;
    private readonly float height;
    public Point Local(Point world) => ToPoint(space.InverseTransformPoint(ToUnity(world)) / height);
    public Point World(Point local) => ToPoint(space.TransformPoint(ToUnity(local) * height));

    public SpringPlayer(SpringRig rig, Transform[] nodes, float scale, Transform space = null,
        float height = 1, string modelId = null)
    {
        this.space = space;
        this.height = height;
        ModelId = modelId;
        this.rig = rig;
        this.nodes = nodes;
        this.scale = scale;
        obstacles = new SpringObstacle[rig.Colliders.Length];
        states = new State[rig.Segments.Length];
        for (int i = 0; i < states.Length; i++)
        {
            var segment = rig.Segments[i];
            var head = nodes[segment.Head];
            var delta = nodes[segment.Tail].position - head.position;
            states[i] = new State
            {
                Head = head, Parent = head.parent,
                Center = segment.Center < 0 ? null : nodes[segment.Center],
                LocalRotation = head.localRotation,
                Axis = head.InverseTransformDirection(delta.normalized),
                Length = delta.magnitude
            };
        }
    }

    public int Count => states.Length;
    public Vector3 Head(int i) => states[i].Head.position;
    public Vector3 Tail(int i) => nodes[rig.Segments[i].Tail].position;
    public SpringPull Grab(int i) => new(rig.Segments, i);

    public void Pull(SpringPull pull)
    {
        goals ??= new Point?[states.Length];
        pull.Points[0] = ToPoint(Head(pull.Path[0]));
        for (int j = 0; j < pull.Path.Length; j++)
        {
            int index = pull.Path[j];
            pull.Lengths[j] = states[index].Length;
            pull.Points[j + 1] = ToPoint(Tail(index));
        }
        pull.Solve();
        for (int j = 0; j < pull.Path.Length; j++) goals[pull.Path[j]] = pull.Points[j + 1];
    }

    public void Animate(Vector3 hip, float seconds, bool firstFrame)
    {
        if (seconds <= 0)
        {
            if (goals != null) Array.Clear(goals);
            return;
        }
        bool reset = firstFrame || lastSeconds <= 0 || seconds > .15f || (lastHip - hip).sqrMagnitude > 1f;
        lastHip = hip;
        seconds = Math.Clamp(seconds, .001f, .05f);
        for (int i = 0; i < obstacles.Length; i++)
        {
            var shape = rig.Colliders[i];
            var bone = nodes[shape.Node];
            var a = ToPoint(bone.TransformPoint(ToUnity(shape.Offset)));
            var b = shape.Tail == shape.Offset ? a : ToPoint(bone.TransformPoint(ToUnity(shape.Tail)));
            var size = bone.lossyScale;
            obstacles[i] = new SpringObstacle(a, b, shape.Radius *
                MathF.Max(MathF.Abs(size.x), MathF.Max(MathF.Abs(size.y), MathF.Abs(size.z))));
        }
        for (int i = 0; i < states.Length; i++)
        {
            ref var state = ref states[i];
            if (state.Length < .00001f || !float.IsFinite(state.Length)) continue;
            var initial = state.Parent.rotation * state.LocalRotation;
            var axis = initial * state.Axis;
            var head = ToPoint(state.Head.position);
            if (goals?[i] is Point goal)
            {
                goals[i] = null;
                var held = SpringSolver.Constrain(rig.Segments[i], head, ToPoint(axis), state.Length, goal, scale, obstacles);
                state.Previous = state.Current = state.Store(held);
                state.Head.rotation = Quaternion.FromToRotation(axis, ToUnity(held - head)) * initial;
                continue;
            }
            if (reset)
            {
                state.Head.localRotation = state.LocalRotation;
                state.Previous = state.Current = state.Store(head + ToPoint(axis) * state.Length);
                continue;
            }
            var next = SpringSolver.Step(rig.Segments[i], head, ToPoint(axis), state.Length,
                state.World(state.Previous), state.World(state.Current), seconds, lastSeconds, scale, obstacles);
            state.Previous = state.Current;
            state.Current = state.Store(next);
            state.Head.rotation = Quaternion.FromToRotation(axis, ToUnity(next - head)) * initial;
        }
        lastSeconds = seconds;
    }
}
