// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// Read the prefab's rest pose, never an arbitrary animation frame. Only the
// temporary transform hierarchy gets an Animator with the generated avatar.
internal static class CorpseRig
{
    private static string JointName(string name) => name.StartsWith("mixamorig", StringComparison.Ordinal)
        ? name[9..].TrimStart(':', '_') : "";

    public static Transform Hips(Animator rig) => rig.GetComponentsInChildren<Transform>(true)
        .FirstOrDefault(t => JointName(t.name) == "Hips");

    internal static (Avatar, float) Build(Animator live)
    {
        var prefab = Resources.FindObjectsOfTypeAll<Animator>().FirstOrDefault(a => a &&
            a.avatar == live.avatar && !a.gameObject.scene.IsValid() && Hips(a));
        if (!prefab) throw new InvalidDataException("Corpse rest skeleton not loaded.");
        var root = new GameObject(live.name);
        root.SetActive(false);
        Avatar avatar = null;
        try
        {
            var names = HumanTrait.BoneName;
            var human = new List<HumanBone>();
            var skeleton = new List<SkeletonBone> { AvatarDefinition.Joint(root.transform, "") };
            var hip = Hips(prefab);
            void Copy(Transform source, Transform parent)
            {
                var node = new GameObject(source.name).transform;
                node.SetParent(parent, false);
                node.localPosition = source.localPosition;
                node.localRotation = source.localRotation;
                node.localScale = source.localScale;
                skeleton.Add(AvatarDefinition.Joint(node, parent.name));
                string joint = JointName(node.name) switch
                {
                    "Spine1" => "Chest", "Spine2" => "UpperChest",
                    "LeftUpLeg" => "LeftUpperLeg", "RightUpLeg" => "RightUpperLeg",
                    "LeftLeg" => "LeftLowerLeg", "RightLeg" => "RightLowerLeg",
                    "LeftArm" => "LeftUpperArm", "RightArm" => "RightUpperArm",
                    "LeftForeArm" => "LeftLowerArm", "RightForeArm" => "RightLowerArm",
                    "LeftToeBase" => "LeftToes", "RightToeBase" => "RightToes",
                    var other => other
                };
                if (Enum.TryParse<HumanBodyBones>(joint, out var bone) && Enum.IsDefined(bone) &&
                    bone < HumanBodyBones.LastBone)
                    human.Add(new HumanBone { m_BoneName = node.name, m_HumanName = names[(int)bone],
                        limit = new HumanLimit { m_UseDefaultValues = 1 } });
                for (int i = 0; i < source.childCount; i++)
                {
                    var child = source.GetChild(i);
                    if (child == hip || hip.IsChildOf(child) || JointName(child.name).Length > 0) Copy(child, node);
                }
            }
            var first = hip;
            while (first.parent && first.parent != prefab.transform) first = first.parent;
            Copy(first, root.transform);
            if (human.Count < 15) throw new InvalidDataException("Incomplete corpse skeleton.");
            avatar = PoseHandle.Build(root, AvatarDefinition.Describe(human,
                new Il2CppReferenceArray<SkeletonBone>(skeleton.ToArray())));
            var animator = root.AddComponent<Animator>();
            animator.avatar = avatar;
            root.SetActive(true);
            animator.Rebind();
            float scale = animator.humanScale;
            if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid corpse scale.");
            return (avatar, scale);
        }
        catch
        {
            if (avatar) Object.Destroy(avatar);
            throw;
        }
        finally { Object.Destroy(root); }
    }
}
