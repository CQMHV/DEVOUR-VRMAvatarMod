// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

internal sealed class DollHeadView : IDisposable
{
    internal static IEnumerable<GameObject> Roots()
    {
        foreach (var item in Object.FindObjectsOfType<DollHeadBehaviour>())
            if (item) yield return item.gameObject;
        foreach (var altar in Object.FindObjectsOfType<SurvivalCarnivalAltarController>())
            if (altar && altar.frightenedEyeMovement) yield return altar.frightenedEyeMovement.gameObject;
    }

    private readonly MeshRenderer[] originals;
    private readonly HashSet<MeshRenderer> suppressed = new();
    private readonly GameObject anchor;

    internal DollHeadView(GameObject root, ModelAssets assets, bool[][] masks)
    {
        originals = root.GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => r && (r.name.StartsWith("Head_Low", StringComparison.Ordinal) ||
                r.name.StartsWith("LeftEye_Low", StringComparison.Ordinal) ||
                r.name.StartsWith("RightEye_Low", StringComparison.Ordinal))).ToArray();
        var native = originals.First(r => r.name == "Head_Low");
        var reference = native.GetComponent<MeshFilter>().sharedMesh.bounds;
        var pieces = assets.HeadMeshes(masks);
        var bounds = pieces[0].Mesh.bounds;
        foreach (var piece in pieces) bounds.Encapsulate(piece.Mesh.bounds);
        float scale = reference.size.x / bounds.size.x;
        if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid doll head size");
        anchor = new GameObject(ModInfo.Title);
        anchor.SetActive(false);
        try
        {
            anchor.transform.SetParent(root.transform, false);
            anchor.transform.localPosition = native.transform.localPosition + reference.center;
            anchor.transform.localScale = Vector3.one * scale;
            foreach (var (mesh, materials) in pieces)
            {
                var part = new GameObject("Head") { layer = native.gameObject.layer };
                part.transform.SetParent(anchor.transform, false);
                part.transform.localPosition = -bounds.center;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = materials;
            }
        }
        catch { Dispose(); throw; }
    }

    public void Animate()
    {
        if (!anchor) return;
        bool show = originals.Any(r => r && r.enabled && r.gameObject.activeInHierarchy &&
            r.name.StartsWith("Head_Low", StringComparison.Ordinal));
        if (anchor.activeSelf != show) anchor.SetActive(show);
        if (!show) { Restore(); return; }
        foreach (var part in originals)
        {
            if (!part || part.forceRenderingOff) continue;
            suppressed.Add(part);
            part.forceRenderingOff = true;
        }
    }

    private void Restore()
    {
        foreach (var part in suppressed)
            if (part) part.forceRenderingOff = false;
        suppressed.Clear();
    }

    public void Dispose()
    {
        Restore();
        if (anchor)
        {
            anchor.SetActive(false);
            Object.Destroy(anchor);
        }
    }
}
