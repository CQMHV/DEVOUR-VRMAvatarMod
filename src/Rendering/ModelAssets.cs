// SPDX-License-Identifier: AGPL-3.0-only
using System.Runtime.InteropServices;
using Devour.VRMAvatarMod.Models;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// Created and disposed on the Unity thread. One copy of each asset per active model ID.
internal sealed class ModelAssets : IDisposable
{
    private readonly List<Object> owned = new();
    private readonly List<(Material Material, Color Fill)> fills = new();
    private float appliedFill;
    private readonly List<(Material Material, int Original)> depthCandidates = new();

    private void ApplyDepthFix(object sender, EventArgs args)
    {
        bool enabled = Plugin.DepthFix.Value;
        foreach (var (mat, original) in depthCandidates)
            if (mat) mat.renderQueue = Finish.DepthQueue(enabled, original);
    }

    public void SetNightFill(bool enabled)
    {
        float amount = enabled ? Plugin.NightFill.Value : 0;
        if (appliedFill == amount) return;
        foreach (var (material, color) in fills)
        {
            if (!material) continue;
            material.SetColor("_EmissionColor", new Color(color.r * amount, color.g * amount, color.b * amount, 1));
            if (amount > 0) material.EnableKeyword("_EMISSION");
            else material.DisableKeyword("_EMISSION");
        }
        appliedFill = amount;
    }
    private readonly List<(int Node, int[] Bones, Mesh Mesh, Material[] Materials, FaceBinding[] Face)> groups = new();
    public readonly Part[] Parts;
    public readonly SpringRig Springs;
    public readonly string ModelId;

    public ModelAssets(Model data)
    {
        Parts = data.Nodes;
        Springs = data.Springs;
        ModelId = data.Info.Id;
        try
        {
            var inspect = data.Materials.Where(m => m.SampleDepthCoverage).Select(m => m.Texture).ToHashSet();
            var solid = new HashSet<int>();
            var textures = new Texture2D[data.Maps.Length];
            for (int i = 0; i < textures.Length; i++)
            {
                bool sample = inspect.Contains(i);
                var texture = textures[i] = Own(Decode(data.Maps[i], sample));
                if (!sample) continue;
                if (Finish.MostlyOpaque(texture.width, texture.height, (x, y) => texture.GetPixel(x, y).a))
                    solid.Add(i);
                texture.Apply(false, true);
            }
            var materials = data.Materials.Select(m =>
            {
                var mat = MakeMaterial(m, textures);
                if (m.SampleDepthCoverage && solid.Contains(m.Texture))
                    depthCandidates.Add((mat, mat.renderQueue));
                return mat;
            }).ToArray();
            if (depthCandidates.Count != 0)
            {
                ApplyDepthFix(null, EventArgs.Empty);
                Plugin.DepthFix.SettingChanged += ApplyDepthFix;
            }
            foreach (var group in data.Groups)
            {
                var mesh = MakeMesh(group, data.Materials);
                groups.Add((group.Node, group.Bones, mesh,
                    group.Sections.Select(section => materials[section.Material]).ToArray(), AddShapes(mesh, group)));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private T Own<T>(T resource) where T : Object
    {
        owned.Add(resource);
        // Unity cannot trace this managed cache while no scene renderer references the asset.
        // The last user releases it explicitly in Dispose.
        resource.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        return resource;
    }

    public bool IsUsable
    {
        get
        {
            if (groups.Count == 0 || owned.Count == 0) return false;
            foreach (var asset in owned)
                if (!asset) return false;
            foreach (var group in groups)
                if (group.Mesh.vertexCount == 0 || group.Mesh.subMeshCount != group.Materials.Length ||
                    group.Mesh.blendShapeCount < group.Face.Length) return false;
            return true;
        }
    }

    public static Texture2D MakeTexture(Map map) => Decode(map, false);

    private static Texture2D Decode(Map map, bool sample)
    {
        if (map.Width > SystemInfo.maxTextureSize || map.Height > SystemInfo.maxTextureSize)
            throw new InvalidDataException("Texture exceeds this GPU's maximum size");
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!ImageConversion.LoadImage(texture, map.Encoded, !sample) ||
                texture.width != map.Width || texture.height != map.Height)
                throw new InvalidDataException("Unable to decode VRM texture");
            return texture;
        }
        catch { Object.Destroy(texture); throw; }
    }

    private Material MakeMaterial(Finish m, Texture2D[] textures)
    {
        const string shaderName = "Standard";
        var shader = Shader.Find(shaderName);
        if (!shader || !shader.isSupported) throw new InvalidDataException("Shader not available: " + shaderName);
        var mat = Own(new Material(shader));
        var c = m.Color;
        var uv = m.TilingOffset;
        if (m.Texture >= 0)
        {
            const string prop = "_MainTex";
            mat.SetTexture(prop, textures[m.Texture]);
            mat.SetTexture("_EmissionMap", textures[m.Texture]);
            mat.SetTextureScale(prop, new Vector2(uv[0], uv[1]));
            mat.SetTextureOffset(prop, new Vector2(uv[2], uv[3]));
        }
        mat.SetColor("_Color", new Color(c[0], c[1], c[2], c[3]));
        // Add a small floor to avatar albedo in unlit areas without adding lights to the world.
        fills.Add((mat, new Color(c[0], c[1], c[2], 1)));
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        void Float(string property, float value) { if (mat.HasProperty(property)) mat.SetFloat(property, value); }
        Float("_Glossiness", 0.12f);
        if (m.Mode == SurfaceMode.Cutout)
        {
            mat.EnableKeyword("_ALPHATEST_ON");
            Float("_Mode", 1);
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            Float("_Cutoff", m.Cutoff);
            mat.renderQueue = (int)RenderQueue.AlphaTest;
        }
        if (m.Mode == SurfaceMode.Transparent)
        {
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            Float("_Mode", 2);
            Float("_ZWrite", m.TransparentWithZWrite ? 1 : 0);
            Float("_SrcBlend", (float)BlendMode.SrcAlpha);
            Float("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            // UniVRM draws depth-writing blends at the start of Unity's transparent range.
            int queue = m.TransparentWithZWrite ? (int)RenderQueue.GeometryLast + 1 : (int)RenderQueue.Transparent;
            mat.renderQueue = queue + m.RenderQueueOffset;
        }
        return mat;
    }

    private Mesh MakeMesh(Group g, Finish[] finishes)
    {
        var mesh = Own(new Mesh());
        if (g.Vertices.Length / 3 > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = MemoryMarshal.Cast<float, Vector3>(g.Vertices.AsSpan()).ToArray();
        mesh.normals = MemoryMarshal.Cast<float, Vector3>(g.Normals.AsSpan()).ToArray();
        mesh.uv = MemoryMarshal.Cast<float, Vector2>(g.UV.AsSpan()).ToArray();
        mesh.subMeshCount = g.Sections.Length;
        for (int i = 0; i < g.Sections.Length; ++i)
        {
            var section = g.Sections[i];
            // Built-in Standard culls back faces, so add reversed triangles only where requested.
            var indices = Geometry.Indices(section, finishes[section.Material].DoubleSided);
            mesh.SetTriangles(indices, i);
        }

        if (g.Bones.Length > 0)
        {
            mesh.bindposes = MemoryMarshal.Cast<float, Matrix4x4>(g.InverseBind.AsSpan()).ToArray();
            var weights = new BoneWeight[g.Counts.Length];
            int next = 0;
            for (int v = 0; v < weights.Length; ++v)
            {
                var length = g.Counts[v];
                var x = g.Weights[next++];
                var y = length >= 2 ? g.Weights[next++] : default;
                var z = length >= 3 ? g.Weights[next++] : default;
                var w = length == 4 ? g.Weights[next++] : default;
                weights[v] = new BoneWeight
                {
                    boneIndex0 = x.Index, weight0 = x.Weight, boneIndex1 = y.Index, weight1 = y.Weight,
                    boneIndex2 = z.Index, weight2 = z.Weight, boneIndex3 = w.Index, weight3 = w.Weight
                };
            }
            mesh.boneWeights = weights;
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    private static FaceBinding[] AddShapes(Mesh mesh, Group group)
    {
        var bindings = new FaceBinding[group.Shapes.Length];
        for (int i = 0; i < bindings.Length; i++)
        {
            var shape = group.Shapes[i];
            var positions = MemoryMarshal.Cast<float, Vector3>(shape.Positions.AsSpan()).ToArray();
            var normals = shape.Normals == null ? null : MemoryMarshal.Cast<float, Vector3>(shape.Normals.AsSpan()).ToArray();
            mesh.AddBlendShapeFrame($"{shape.Key}_{i}", 100f, positions, normals, null);
            bindings[i] = new FaceBinding(shape.Key, shape.Weight, shape.Binary);
        }
        return bindings;
    }

    public (Transform[] Nodes, Dictionary<BoneSlot, Transform> Slots, float Height) Instantiate(
        Transform parent, int layer, FacePlayer face, MonsterDissolve dissolve)
    {
        if (!IsUsable) throw new InvalidDataException("Incomplete VRM assets before binding");
        var nodes = new Transform[Parts.Length];
        var target = new Dictionary<BoneSlot, Transform>();
        for (int i = 0; i < nodes.Length; i++)
        {
            var part = Parts[i];
            var t = new GameObject(part.BoneSlot.ToString()).transform;
            nodes[i] = t;
            t.gameObject.layer = layer;
            t.SetParent(i == 0 ? parent : nodes[part.Parent], false);
            BindTransform(t, part.Pose);
            if (part.BoneSlot != BoneSlot.None) target.Add(part.BoneSlot, t);
        }
        return (nodes, target, AddRenderers(nodes, parent, face, dissolve));
    }

    internal void RestoreBindPose(Transform[] nodes)
    {
        for (int i = 0; i < nodes.Length; i++) BindTransform(nodes[i], Parts[i].Pose);
    }

    private static void BindTransform(Transform t, float[] p)
    {
        t.localPosition = new Vector3(p[0], p[1], p[2]);
        t.localRotation = new Quaternion(p[3], p[4], p[5], p[6]);
        t.localScale = new Vector3(p[7], p[8], p[9]);
    }

    private float AddRenderers(Transform[] transforms, Transform body, FacePlayer face, MonsterDissolve dissolve)
    {
        float top = 0;
        foreach (var g in groups)
        {
            var go = transforms[g.Node].gameObject;
            Renderer renderer;
            if (g.Bones.Length > 0 || g.Face.Length > 0)
            {
                var skin = go.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = g.Mesh;
                if (g.Bones.Length > 0) skin.bones = g.Bones.Select(b => transforms[b]).ToArray();
                if (!skin.sharedMesh || skin.sharedMesh.blendShapeCount < g.Face.Length)
                    throw new InvalidDataException("Incomplete VRM skin before facial animation");
                if (g.Face.Length > 0) face.Add(skin, g.Face);
                skin.updateWhenOffscreen = true;
                renderer = skin;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = g.Mesh;
                renderer = go.AddComponent<MeshRenderer>();
            }
            renderer.sharedMaterials = g.Materials;
            var bounds = g.Mesh.bounds;
            var matrix = body.worldToLocalMatrix * transforms[g.Node].localToWorldMatrix;
            var radius = bounds.extents;
            float extent = Math.Abs(matrix.m10) * radius.x + Math.Abs(matrix.m11) * radius.y
                + Math.Abs(matrix.m12) * radius.z;
            float center = matrix.MultiplyPoint3x4(bounds.center).y;
            top = Math.Max(top, center + extent);
            dissolve?.Add(renderer, g.Materials, MonsterDissolve.Range.From(matrix.m10, matrix.m11,
                matrix.m12, matrix.m13), center - extent, center + extent);
        }
        return top;
    }

    private (Mesh Mesh, Material[] Materials)[] headMeshes;

    internal (Mesh Mesh, Material[] Materials)[] HeadMeshes(bool[][] masks)
    {
        if (headMeshes != null) return headMeshes;
        var frames = new Matrix4x4[Parts.Length];
        for (int i = 0; i < Parts.Length; i++)
        {
            var p = Parts[i].Pose;
            var local = Matrix4x4.TRS(new(p[0], p[1], p[2]), new(p[3], p[4], p[5], p[6]), new(p[7], p[8], p[9]));
            frames[i] = i == 0 ? local : frames[Parts[i].Parent] * local;
        }
        // Use the same facing convention as the turntable, independent of the
        // authored bind-pose yaw. The native loose head looks along local +Z.
        Vector3 Position(BoneSlot slot) =>
            frames[Array.FindIndex(Parts, p => p.BoneSlot == slot)].MultiplyPoint3x4(Vector3.zero);
        var across = Position(BoneSlot.RightArm) - Position(BoneSlot.LeftArm);
        var forward = Vector3.Cross(across, Vector3.up).normalized;
        var facing = Matrix4x4.Rotate(Quaternion.Euler(0, -Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 0));
        var result = new List<(Mesh, Material[])>();
        for (int i = 0; i < groups.Count; i++)
        {
            if (masks[i] is not { } mask) continue;
            var g = groups[i];
            var indices = new Dictionary<int, int>();
            var faces = new List<int[]>();
            var materials = new List<Material>();
            for (int j = 0; j < g.Materials.Length; j++)
            {
                var tris = DollGeometry.Cut(mask, g.Mesh.GetTriangles(j).ToArray(), indices);
                if (tris.Length == 0) continue;
                faces.Add(tris);
                materials.Add(g.Materials[j]);
            }
            if (indices.Count == 0) continue;
            var mesh = Own(new Mesh());
            if (indices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            var vertices = g.Mesh.vertices.ToArray();
            var normals = g.Mesh.normals.ToArray();
            var uv = g.Mesh.uv.ToArray();
            var frame = facing * frames[g.Node];
            var normal = frame.inverse.transpose;
            var kept = new int[indices.Count];
            foreach (var (from, to) in indices) kept[to] = from;
            mesh.vertices = kept.Select(k => frame.MultiplyPoint3x4(vertices[k])).ToArray();
            mesh.normals = kept.Select(k => normal.MultiplyVector(normals[k]).normalized).ToArray();
            mesh.uv = kept.Select(k => uv[k]).ToArray();
            mesh.subMeshCount = faces.Count;
            for (int j = 0; j < faces.Count; j++) mesh.SetTriangles(faces[j], j);
            mesh.RecalculateBounds();
            result.Add((mesh, materials.ToArray()));
        }
        if (result.Count == 0) throw new InvalidDataException("VRM has no detachable head geometry");
        return headMeshes = result.ToArray();
    }

    public void Dispose()
    {
        if (depthCandidates.Count != 0)
        {
            Plugin.DepthFix.SettingChanged -= ApplyDepthFix;
            depthCandidates.Clear();
        }
        for (int i = owned.Count - 1; i >= 0; --i)
        {
            var asset = owned[i];
            if (!asset) continue;
            asset.hideFlags &= ~HideFlags.DontUnloadUnusedAsset;
            Object.Destroy(asset);
        }
        owned.Clear();
        fills.Clear();
    }
}
