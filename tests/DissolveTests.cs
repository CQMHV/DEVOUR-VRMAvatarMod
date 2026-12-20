// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;

namespace Il2CppSystem.Collections.Generic
{
    internal class List<T> : System.Collections.Generic.List<T> { }
}

namespace UnityEngine.Rendering
{
    internal enum RenderQueue { AlphaTest = 2450 }
    internal enum BlendMode { Zero, One, SrcAlpha = 5, OneMinusSrcAlpha = 10 }
}

namespace UnityEngine
{
    internal partial class Object
    {
        public static void Destroy(Object obj) => obj.Destroyed = true;
    }

    internal class MaterialPropertyBlock
    {
        public float? Value;
        public bool isEmpty => !Value.HasValue;
        public bool HasFloat(string key) => key == "_DissolveAmount" && !isEmpty;
        public float GetFloat(string key) => Value.Value;
    }

    internal partial class Renderer
    {
        public Material[] sharedMaterials = [];
        public float? Global, Indexed;
        public bool HasPropertyBlock() => Global.HasValue || Indexed.HasValue;
        public void GetPropertyBlock(MaterialPropertyBlock block) => block.Value = Global;
        public void GetPropertyBlock(MaterialPropertyBlock block, int slot) => block.Value = Indexed;
        public void GetSharedMaterials(List<Material> slots)
        {
            slots.Clear();
            slots.AddRange(sharedMaterials);
        }
    }

    internal sealed class Material : Object
    {
        public Object shader = new();
        private readonly Dictionary<string, float> values = new();
        private readonly Dictionary<string, object> textures = new();
        private readonly HashSet<string> keywords = new();
        public int renderQueue;
        public Material() { }
        public Material(Material source)
        {
            shader = source.shader;
            values = new(source.values);
            textures = new(source.textures);
            keywords = new(source.keywords);
        }
        public bool HasProperty(string key) => values.ContainsKey(key);
        public float GetFloat(string key) => values.GetValueOrDefault(key);
        public void SetFloat(string key, float value) => values[key] = value;
        public float GetColor(string key) => GetFloat(key);
        public void SetColor(string key, float value) => SetFloat(key, value);
        public object GetTexture(string key) => textures.GetValueOrDefault(key);
        public void SetTexture(string key, object value) => textures[key] = value;
        public float GetTextureScale(string key) => GetFloat(key + "Scale");
        public void SetTextureScale(string key, float value) => SetFloat(key + "Scale", value);
        public float GetTextureOffset(string key) => GetFloat(key + "Offset");
        public void SetTextureOffset(string key, float value) => SetFloat(key + "Offset", value);
        public bool IsKeywordEnabled(string key) => keywords.Contains(key);
        public void EnableKeyword(string key) => keywords.Add(key);
        public void DisableKeyword(string key) => keywords.Remove(key);
        public void SetOverrideTag(string key, string tag) { }
    }
}

internal static class DissolveTests
{
    public static void Run(Action<bool, string> check)
    {
        const string amount = "_DissolveAmount";
        var template = new Material();
        template.shader.name = "Shader Graphs/Dissolve";
        template.SetFloat(amount, 0);
        template.SetTexture("_GuideTexture", "noise");
        var other = new Material();
        other.SetFloat(amount, 1);
        var body = new SkinnedMeshRenderer { sharedMaterials = [other, template] };
        var hair = new Material { renderQueue = 2501 };
        hair.EnableKeyword("_ALPHABLEND_ON");
        hair.SetFloat("_ZWrite", 1);
        hair.SetTexture("_MainTex", "hair");
        hair.SetTextureScale("_MainTex", 2);
        hair.SetColor("_Color", .4f);
        var mask = new Material();
        mask.EnableKeyword("_ALPHATEST_ON");
        mask.SetFloat("_Cutoff", .6f);
        Material[] shared = [hair, mask];
        var first = new Renderer { sharedMaterials = shared };
        var second = new Renderer { sharedMaterials = shared };
        var boots = new Renderer { sharedMaterials = [mask] };
        using var effect = new MonsterDissolve([body]);
        var up = MonsterDissolve.Range.From(0, 1, 0, 0);
        effect.Add(first, shared, up, 1, 2);
        effect.Add(boots, boots.sharedMaterials, MonsterDissolve.Range.From(0, 0, -2, 1), -1, 0);
        effect.Tick();
        check(first.sharedMaterials == shared, "ordinary materials untouched at zero");
        template.SetFloat(amount, .7f);
        effect.Tick();
        var clone = first.sharedMaterials[0];
        check(clone != hair && clone != template && clone.shader == template.shader &&
            clone.GetFloat(amount) == .7f && (string)clone.GetTexture("_GuideTexture") == "noise", "game shader and noise");
        check((string)clone.GetTexture("_MainTex") == "hair" && clone.GetTextureScale("_MainTex") == 2 &&
            clone.GetColor("_Color") == .4f, "VRM texture and tint");
        check(clone.renderQueue == 2501 && clone.GetFloat("_BUILTIN_ZWrite") == 1 &&
            clone.IsKeywordEnabled("_BUILTIN_SURFACE_TYPE_TRANSPARENT"), "transparent depth");
        check(first.sharedMaterials[1].GetFloat("_Cutoff") == .6f, "alpha test threshold");
        check(clone.GetFloat("_MinValue") == -1 && clone.GetFloat("_MaxValue") == 2, "shared vertical span");
        var boot = boots.sharedMaterials[0];
        check(boot.IsKeywordEnabled("_AXIS_Z") && boot.GetFloat("_MinValue") == -.5f &&
            boot.GetFloat("_MaxValue") == 1 && boot.GetFloat("_Invert_Direction") == 1, "rotated local space");
        var peer = new SkinnedMeshRenderer { sharedMaterials = [template], Global = .2f };
        using var another = new MonsterDissolve([peer]);
        another.Add(second, shared, up, 0, 2);
        another.Tick();
        check(second.sharedMaterials[0] != clone && second.sharedMaterials[0].GetFloat(amount) == .2f &&
            clone.GetFloat(amount) == .7f && !hair.HasProperty(amount), "independent simultaneous dissolves");
        body.Global = .5f;
        body.Indexed = .3f;
        effect.Tick();
        check(clone == first.sharedMaterials[0] && clone.GetFloat(amount) == .3f &&
            template.GetFloat(amount) == .7f, "reverse progress uses indexed override without rewriting game");
        body.Indexed = 0;
        effect.Tick();
        check(clone.Destroyed && boot.Destroyed && first.sharedMaterials == shared && !hair.Destroyed,
            "reverse completion restores originals");
        body.Indexed = null;
        effect.Tick();
        var replay = first.sharedMaterials[0];
        check(replay.GetFloat(amount) == .5f, "renderer override after reverse");
        body.sharedMaterials = [other];
        effect.Tick();
        check(replay.Destroyed && first.sharedMaterials == shared, "material swap releases clones");
        var remaining = second.sharedMaterials[0];
        another.Dispose();
        check(remaining.Destroyed && second.sharedMaterials == shared && !template.Destroyed, "despawn cleanup");
    }
}
