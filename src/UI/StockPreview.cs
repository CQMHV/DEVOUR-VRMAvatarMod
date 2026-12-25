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
    private AsyncOperationHandle<GameObject> outfit;
    private bool requestedOutfit;

    private static string BonePath(Transform root, Transform bone)
    {
        var path = new Stack<string>();
        while (bone && bone != root)
        {
            path.Push(bone.name);
            bone = bone.parent;
        }
        if (!bone) throw new InvalidDataException("Bone outside original outfit");
        return string.Join("/", path);
    }

    internal IEnumerable<string> Prepare(Target slot, Animator original, Dictionary<int, Transform> copies, bool spider, Transform prop)
    {
        Transform Copy(Transform t) => t ? copies[t.GetInstanceID()] : null;
        var root = original.transform;
        center = new GameObject("Center").transform;
        center.SetParent(turntable.transform, false);
        // The animator copy starts at unit scale. Keep the prefab hierarchy's
        // scale outside the sampled animator, including non-uniform crawler rigs.
        center.localScale = root.lossyScale;
        Copy(root).SetParent(center, false);
        // SurvivalCultist contains the rig and held props, but the actual player
        // skins come from the outfit addressable. Never instantiate its scripts.
        if (slot == Target.Player)
        {
            outfit = Addressables.LoadAssetAsync<GameObject>(IdleProfile.RobeKey);
            requestedOutfit = true;
            while (!outfit.IsDone) yield return "load player outfit";
            if (!outfit.Result) throw new InvalidDataException("Missing " + IdleProfile.RobeKey);
            var skeleton = Copy(root);
            root = outfit.Result.transform;
            copies.Add(root.GetInstanceID(), skeleton);
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!IdleProfile.IncludePart(slot, skin.name, null)) continue;
                var node = new GameObject(skin.name).transform;
                node.SetParent(skeleton, false);
                node.localPosition = skin.transform.localPosition;
                node.localRotation = skin.transform.localRotation;
                node.localScale = skin.transform.localScale;
                copies.Add(skin.transform.GetInstanceID(), node);
                foreach (var bone in skin.bones.Append(skin.rootBone))
                {
                    if (!bone || copies.ContainsKey(bone.GetInstanceID())) continue;
                    var path = BonePath(root, bone);
                    var match = skeleton.Find(path);
                    if (!match) throw new InvalidDataException("Missing robe bone " + path);
                    copies.Add(bone.GetInstanceID(), match);
                }
            }
        }
        foreach (var part in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!part || !part.enabled) continue;
            if (spider)
            {
                if (part.transform.parent?.name != "Spider Form" ||
                    !IdleProfile.IncludePart(Target.Boss, part.name, null)) continue;
            }
            else
            {
                if (!IdleProfile.IncludePart(slot, part.name, part.transform.parent?.name)) continue;
                var node = part.transform;
                while (node != root && (node.gameObject.activeSelf || node == prop)) node = node.parent;
                if (node != root) continue;
            }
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

        if (slot == Target.Player)
        {
            // The outfit prefab ships with a black loading placeholder.
            var robe = Addressables.LoadAssetAsync<Material>("Robes/Default");
            handles.Add(robe);
            while (!robe.IsDone) yield return "load player robe";
            if (!robe.Result) throw new InvalidDataException("Missing Robes/Default");
            foreach (var part in parts.Values)
            {
                var materials = part.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!materials[i] || materials[i].name != "RobeTextureLoading") continue;
                    materials[i] = robe.Result;
                    changed = true;
                }
                if (changed) part.sharedMaterials = materials;
            }
        }

        foreach (var loader in root.GetComponentsInChildren<AddressableMaterialLoader>(true))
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
        // Sample only the skeleton that drives the visible skins. Mesh import
        // scales (100 on Sam and Nathan) must never enter the framing calculation.
        turntable.transform.position = Vector3.zero;
        turntable.transform.localRotation = Quaternion.identity;
        center.localPosition = Vector3.zero;
        var frame = new StockFrame();
        foreach (var part in parts.Values)
        {
            if (part.TryCast<SkinnedMeshRenderer>() is not { } skin) continue;
            foreach (var bone in skin.bones)
                if (bone) frame.Include(bone.position);
        }
        center.localPosition = Vector3.zero - frame.Center;
        turntable.transform.position = origin + Vector3.up * .9f;
    }

    internal Animator CastMember(Transform mount)
    {
        var copy = Object.Instantiate(turntable, mount, false);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        foreach (var part in copy.GetComponentsInChildren<Renderer>(true)) part.enabled = true;
        return copy.GetComponentInChildren<Animator>(true);
    }

    internal void Place(Vector3 origin, Quaternion yaw, Vector3 offset, Quaternion orientation)
    {
        turntable.transform.position = origin + yaw * offset;
        turntable.transform.localRotation = yaw * orientation;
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
        if (requestedOutfit) Addressables.Release(outfit);
        requestedOutfit = false;
    }
}
