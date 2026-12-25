// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using Photon.Bolt;
using UnityEngine;

namespace Devour.VRMAvatarMod.UI;

// Main-thread indexes live only as long as their fitting room.
internal sealed class PreviewResources
{
    internal PrefabDatabase Database;
    private readonly Dictionary<string, GameObject> prefabs = new();
    private readonly Dictionary<string, RuntimeAnimatorController> controllers = new();
    private readonly Dictionary<int, Dictionary<string, AnimationClip>> clips = new();
    internal readonly PreviewArchives Archives = new();

    internal GameObject Prefab(string name)
    {
        if (prefabs.TryGetValue(name, out var found) && found) return found;
        return prefabs[name] = Database.Prefabs.FirstOrDefault(p => p && p.name == name);
    }

    internal RuntimeAnimatorController Controller(string name)
    {
        if (controllers.TryGetValue(name, out var found) && found) return found;
        controllers.Clear();
        foreach (var item in Resources.FindObjectsOfTypeAll(Il2CppType.Of<RuntimeAnimatorController>()))
            if (item) controllers.TryAdd(item.name, item.TryCast<RuntimeAnimatorController>());
        return controllers.GetValueOrDefault(name);
    }

    internal AnimationClip[] Clips(RuntimeAnimatorController controller, string[] names)
    {
        int key = controller.GetInstanceID();
        if (!clips.TryGetValue(key, out var index) || names.Any(n => !index.GetValueOrDefault(n)))
        {
            clips[key] = index = new();
            foreach (var clip in controller.animationClips)
                if (clip) index.TryAdd(clip.name, clip);
        }
        return names.Select(n => index.GetValueOrDefault(n)).ToArray();
    }
}
