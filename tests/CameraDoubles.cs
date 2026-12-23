// SPDX-License-Identifier: AGPL-3.0-only
// Narrow host boundary for exercising the real ThirdPerson render callbacks.
namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    internal sealed class Il2CppStructArray<T>(int length)
    {
        public int Length => length;
        private readonly T[] values = new T[length];
        public T this[int i] { get => values[i]; set => values[i] = value; }
    }
}

namespace Il2CppSystem
{
    internal static class Delegate
    {
        public static Result Combine(object previous, object callback) => new(callback);
        public static Result Remove(object previous, object callback) => new(null);
        internal record Result(object Value)
        {
            public T Cast<T>() => (T)Value;
        }
    }
}

namespace UnityEngine
{
    internal sealed class Camera : Behaviour
    {
        public Transform transform = new();
        public float nearClipPlane => .1f;
        public float farClipPlane => 10;
        public Vector3 WorldToViewportPoint(Vector3 v) => v;
        public Vector3 ViewportToWorldPoint(Vector3 v) => v;
        public static CameraCallback onPreCull, onPostRender;
        internal sealed class CameraCallback(Action<Camera> handler)
        {
            public static implicit operator CameraCallback(Action<Camera> action) => new(action);
            public void Invoke(Camera camera) => handler(camera);
        }
    }

    internal readonly record struct Quaternion(Vector3 eulerAngles)
    {
        public static Quaternion Euler(float x, float y, float z) => new(new(x,y,z));
        public static Vector3 operator *(Quaternion rotation, Vector3 direction)
        {
            float yaw = rotation.eulerAngles.y * MathF.PI / 180;
            float pitch = rotation.eulerAngles.x * MathF.PI / 180;
            float z = direction.y * MathF.Sin(pitch) + direction.z * MathF.Cos(pitch);
            return new(direction.x * MathF.Cos(yaw) + z * MathF.Sin(yaw),
                direction.y * MathF.Cos(pitch) - direction.z * MathF.Sin(pitch),
                z * MathF.Cos(yaw) - direction.x * MathF.Sin(yaw));
        }
    }
    internal static class Mathf
    {
        public static float Min(float x, float y) => Math.Min(x, y);
    }
    internal record struct Ray(Vector3 Origin, Vector3 Direction);
    internal sealed class Collider : Object
    {
        public float Surface;
        public bool Raycast(Ray ray, out RaycastHit hit, float length)
        {
            hit = new(this, Surface);
            return Surface > 0 && Surface <= length;
        }
        public Transform transform = new();
        public Behaviour ParentActor;
        public T GetComponentInParent<T>() where T : class => ParentActor as T;
    }
    internal record struct RaycastHit(Collider collider, float distance);
    internal enum QueryTriggerInteraction { Ignore }
    internal static class Physics
    {
        public static float Wall;
        public static RaycastHit[] Actors = [];
        public const int DefaultRaycastLayers = -5;
        public static int SphereCastNonAlloc(Vector3 start, float radius, Vector3 direction,
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> hits,
            float length, int layers, QueryTriggerInteraction triggers)
        {
            int count = 0;
            foreach (var actor in Actors)
                if (actor.distance <= length && count < hits.Length) hits[count++] = actor;
            if (Wall > 0 && Wall <= length && count < hits.Length)
                hits[count++] = new RaycastHit(new Collider(), Wall);
            return count;
        }
    }
}

internal sealed class GhostBehaviour : UnityEngine.Behaviour { }
internal sealed class SpiderBehaviour : UnityEngine.Behaviour { }
internal sealed class BoarBehaviour : UnityEngine.Behaviour { }
internal sealed class CrowBehaviour : UnityEngine.Behaviour { }
internal sealed class MonkeyBehaviour : UnityEngine.Behaviour { }
