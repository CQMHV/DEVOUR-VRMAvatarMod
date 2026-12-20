// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// One instance per monster. The game keeps animating its hidden original renderers.
internal sealed class MonsterDissolve(SkinnedMeshRenderer[] originals) : IDisposable
{
    private const string Amount = "_DissolveAmount";
    private const string Transparent = "_BUILTIN_SURFACE_TYPE_TRANSPARENT";
    private readonly List<(Renderer Target, Material[] Base, Range Space)> targets = new();
    private readonly Dictionary<(Material Base, Range Space), Material> clones = new();
    private readonly Il2CppSystem.Collections.Generic.List<Material> slots = new();
    private MaterialPropertyBlock block;
    private Material template;
    private float previous;
    private bool failed;

    // Map a common vertical interval into each mesh's local coordinates. Avoid
    // dissolving every separate accessory over its own full height.
    internal readonly record struct Range(int Axis, float Scale, float Offset)
    {
        public static Range From(float x, float y, float z, float offset)
        {
            int axis = Math.Abs(x) > Math.Abs(y) ? 0 : 1;
            if (Math.Abs(z) > Math.Max(Math.Abs(x), Math.Abs(y))) axis = 2;
            return new(axis, axis == 0 ? x : axis == 1 ? y : z, offset);
        }
    }

    private float bottom, top;
    public void Add(Renderer target, Material[] materials, Range space, float low, float high)
    {
        targets.Add((target, materials, space));
        bottom = Math.Min(bottom, low);
        top = Math.Max(top, high);
    }

    private (Material Source, float Progress) Read()
    {
        foreach (var part in originals)
        {
            if (!part || !part.enabled || !part.gameObject.activeInHierarchy) continue;
            part.GetSharedMaterials(slots);
            for (int i = 0; i < slots.Count; ++i)
            {
                var mat = slots[i];
                if (!mat || !mat.HasProperty(Amount) || !mat.shader || mat.shader.name != "Shader Graphs/Dissolve") continue;
                float value = mat.GetFloat(Amount);
                if (part.HasPropertyBlock())
                {
                    block ??= new();
                    part.GetPropertyBlock(block, i);
                    if (block.isEmpty) part.GetPropertyBlock(block);
                    if (block.HasFloat(Amount)) value = block.GetFloat(Amount);
                }
                if (float.IsFinite(value) && value > 0) return (mat, value);
            }
        }
        return default;
    }

    public void Tick()
    {
        if (failed) return;
        try
        {
            var (source, progress) = Read();
            if (!source) { Reset(); return; }
            if (template != source)
            {
                Reset();
                template = source;
                foreach (var (target, materials, space) in targets)
                    if (target) target.sharedMaterials = materials.Select(m => Clone(m, space)).ToArray();
            }
            if (progress == previous) return;
            foreach (var mat in clones.Values) mat.SetFloat(Amount, progress);
            previous = progress;
        }
        catch (Exception e)
        {
            failed = true;
            Reset();
            Plugin.Logger.LogWarning("[Monster] Dissolve failed: " + e.Message);
        }
        finally { slots.Clear(); }
    }

    private Material Clone(Material original, Range space)
    {
        if (clones.TryGetValue((original, space), out var existing)) return existing;
        var mat = new Material(template);
        clones.Add((original, space), mat);
        mat.SetTexture("_MainTex", original.GetTexture("_MainTex"));
        mat.SetTextureScale("_MainTex", original.GetTextureScale("_MainTex"));
        mat.SetTextureOffset("_MainTex", original.GetTextureOffset("_MainTex"));
        mat.SetColor("_Color", original.GetColor("_Color"));
        mat.SetTexture("_EmissionMap", original.GetTexture("_EmissionMap"));
        mat.SetColor("_EmissionColor", original.GetColor("_EmissionColor"));
        mat.SetTexture("_BumpMap", null);
        mat.SetTexture("_MetallicGlossMap", null);
        mat.SetTexture("_OcclusionMap", null);
        mat.SetFloat("_Smoothness", original.GetFloat("_Glossiness"));
        mat.SetFloat("_Metallic", original.GetFloat("_Metallic"));
        bool blend = original.IsKeywordEnabled("_ALPHABLEND_ON");
        bool cutout = original.IsKeywordEnabled("_ALPHATEST_ON");
        mat.SetFloat("_Cutoff", cutout ? original.GetFloat("_Cutoff") : 0f);
        if (blend) mat.EnableKeyword(Transparent);
        else mat.DisableKeyword(Transparent);
        mat.SetFloat("_BUILTIN_Surface", blend ? 1 : 0);
        mat.SetFloat("_BUILTIN_SrcBlend", (float)(blend ? BlendMode.SrcAlpha : BlendMode.One));
        mat.SetFloat("_BUILTIN_DstBlend", (float)(blend ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        mat.SetFloat("_BUILTIN_ZWrite", blend ? original.GetFloat("_ZWrite") : 1);
        mat.SetOverrideTag("RenderType", blend ? "Transparent" : "TransparentCutout");
        mat.renderQueue = blend || cutout ? original.renderQueue : (int)RenderQueue.AlphaTest;

        if (float.IsFinite(space.Scale) && Math.Abs(space.Scale) > 1e-6f && top > bottom)
        {
            mat.DisableKeyword("_AXIS_X");
            mat.DisableKeyword("_AXIS_Y");
            mat.DisableKeyword("_AXIS_Z");
            mat.EnableKeyword(space.Axis == 0 ? "_AXIS_X" : space.Axis == 1 ? "_AXIS_Y" : "_AXIS_Z");
            mat.SetFloat("_AXIS", space.Axis);
            float a = (bottom - space.Offset) / space.Scale;
            float b = (top - space.Offset) / space.Scale;
            mat.SetFloat("_MinValue", Math.Min(a, b));
            mat.SetFloat("_MaxValue", Math.Max(a, b));
            if (space.Scale < 0) mat.SetFloat("_Invert_Direction", 1 - template.GetFloat("_Invert_Direction"));
        }
        return mat;
    }

    public void Reset()
    {
        if (clones.Count == 0) return;
        foreach (var (target, materials, _) in targets)
            if (target) target.sharedMaterials = materials;
        foreach (var mat in clones.Values)
            if (mat) Object.Destroy(mat);
        clones.Clear();
        template = null;
        previous = 0;
    }

    public void Dispose() => Reset();
}
