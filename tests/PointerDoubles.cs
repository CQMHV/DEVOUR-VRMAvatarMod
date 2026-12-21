// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;

namespace UnityEngine
{
    internal readonly record struct Vector2(float x, float y);
    internal readonly record struct Rect(float xMin, float yMin, float width, float height)
    {
        public bool Contains(Vector2 p) => p.x >= xMin && p.x < xMin + width && p.y >= yMin && p.y < yMin + height;
    }
    internal static class Application { public static bool isFocused = true; }
    internal static class Input
    {
        public static Vector2 mousePosition;
        public static bool Left, Down, Pin;
        public static bool GetMouseButton(int button) => button == 0 && Left;
        public static bool GetMouseButtonDown(int button) => button == 0 ? Down : Pin;
    }
}

namespace Devour.VRMAvatarMod.Rendering
{
    internal sealed class SpringPlayer(ulong id, float depth)
    {
        public int Count => 1;
        public ulong Entity => id;
        public string ModelId => "model.b";
        public Vector3 Head(int i) => new(.5f, .4f, depth);
        public Vector3 Tail(int i) => new(.5f, .6f, depth);
        public SpringPull Grab(int i) => new([new(0, 1, -1, 0, 1, 0, default, [])], i);
        public System.Numerics.Vector3 Local(System.Numerics.Vector3 p) => p;
        public System.Numerics.Vector3 World(System.Numerics.Vector3 p) => p;
        public SpringPull Applied;
        public void Pull(SpringPull pull) => Applied = pull;
    }
}
