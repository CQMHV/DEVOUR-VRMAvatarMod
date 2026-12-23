// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.UI;

// Only attach visual components to the private, manually sampled skeleton.
// The Bolt prefab, its AI and its gameplay material loaders never run here.
internal sealed class StockPreview(int layer) : IDisposable
{
    private readonly List<AsyncOperationHandle<Material>> handles = new();
    private readonly Dictionary<int, Renderer> parts = new();
    private readonly GameObject turntable = new("Original idle preview");
    private Transform center;

    internal IEnumerable<string> Prepare(Target slot, Animator original, Dictionary<int, Transform> copies)
    {
        Transform Copy(Transform t) => t ? copies[t.GetInstanceID()] : null;
        var root = original.transform;
        center = new GameObject("Center").transform;
        center.SetParent(turntable.transform, false);
        Copy(root).SetParent(center, false);
        foreach (var part in original.GetComponentsInChildren<Renderer>(true))
        {
            if (!part || !part.enabled || !IdleProfile.IncludePart(slot, part.name, part.transform.parent?.name)) continue;
            var node = part.transform;
            while (node != root && node.gameObject.activeSelf) node = node.parent;
            if (node != root) continue;
            var target = Copy(part.transform).gameObject;
            target.layer = layer;
            Renderer output;
            if (part.TryCast<SkinnedMeshRenderer>() is { } skin && skin.sharedMesh)
            {
                var clone = target.AddComponent<SkinnedMeshRenderer>();
                clone.sharedMesh = skin.sharedMesh;
                clone.bones = skin.bones.Select(Copy).ToArray();
                clone.rootBone = Copy(skin.rootBone);
                clone.localBounds = skin.localBounds;
                clone.updateWhenOffscreen = true;
                for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                    clone.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                output = clone;
            }
            else if (part.TryCast<MeshRenderer>() != null && part.GetComponent<MeshFilter>() is { } filter && filter.sharedMesh)
            {
                target.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                output = target.AddComponent<MeshRenderer>();
            }
            else continue;
            output.enabled = false;
            output.sharedMaterials = part.sharedMaterials;
            parts.Add(part.GetInstanceID(), output);
        }
        if (parts.Count == 0) throw new InvalidDataException("No original idle meshes for " + slot);
        yield return "copy meshes";

        foreach (var loader in original.GetComponentsInChildren<AddressableMaterialLoader>(true))
        {
            foreach (var mapping in loader.Mappings)
            {
                var targets = mapping.renderers.Where(r => r && parts.ContainsKey(r.GetInstanceID()))
                    .Select(r => parts[r.GetInstanceID()]).ToArray();
                if (targets.Length == 0) continue;
                var handle = Addressables.LoadAssetAsync<Material>(mapping.assetReference.RuntimeKey);
                handles.Add(handle);
                while (!handle.IsDone) yield return "load material";
                if (!handle.Result) throw new InvalidDataException("Missing material for " + slot);
                foreach (var target in targets)
                {
                    var materials = target.sharedMaterials;
                    materials[mapping.materialsIndex] = handle.Result;
                    target.sharedMaterials = materials;
                }
            }
        }
    }

    internal void Frame(Vector3 origin)
    {
        // Fit the animated silhouette once, including crawlers and the wheelchair.
        var mesh = new Mesh();
        var bounds = new Bounds();
        bool first = true;
        try
        {
            foreach (var part in parts.Values)
            {
                Bounds local;
                if (part.TryCast<SkinnedMeshRenderer>() is { } skin)
                {
                    skin.BakeMesh(mesh);
                    mesh.RecalculateBounds();
                    local = mesh.bounds;
                }
                else local = part.GetComponent<MeshFilter>().sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
                    var point = part.transform.TransformPoint(corner);
                    if (first) bounds = new Bounds(point, Vector3.zero);
                    else bounds.Encapsulate(point);
                    first = false;
                }
            }
        }
        finally { Object.Destroy(mesh); }
        var size = bounds.size;
        float scale = Mathf.Min(1.8f / size.y, 1.35f / Mathf.Max(size.x, size.z));
        if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid original bounds");
        center.localPosition = -bounds.center;
        turntable.transform.localScale = Vector3.one * scale;
        turntable.transform.position = origin + Vector3.up * .9f;
    }

    internal void Show(Quaternion rotation)
    {
        turntable.transform.localRotation = rotation;
        foreach (var part in parts.Values) part.enabled = true;
    }

    internal void Hide()
    {
        foreach (var part in parts.Values) if (part) part.enabled = false;
    }

    public void Dispose()
    {
        if (turntable) Object.Destroy(turntable);
        foreach (var handle in handles) Addressables.Release(handle);
        handles.Clear();
    }
}
