// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace Devour.VRMAvatarMod.Rendering;

internal static class AvatarDefinition
{
    internal static void NameJoints(Transform[] nodes)
    {
        for (int i = 0; i < nodes.Length; i++) nodes[i].name = "Joint" + i;
    }

    public static HumanDescription Describe(Transform root, Transform[] nodes, Part[] parts)
    {
        NameJoints(nodes);
        var names = HumanTrait.BoneName;
        var human = new List<HumanBone>();
        var skeleton = new Il2CppReferenceArray<SkeletonBone>(nodes.Length + 1);
        skeleton[0] = Joint(root, "");
        for (int i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            skeleton[i + 1] = Joint(node, node.parent.name);
            var slot = parts[i].BoneSlot;
            if (slot == BoneSlot.None) continue;
            human.Add(new HumanBone
            {
                m_BoneName = node.name,
                m_HumanName = names[(int)HumanBone(slot)],
                limit = new HumanLimit { m_UseDefaultValues = 1 }
            });
        }
        return Describe(human, skeleton);
    }

    internal static HumanDescription Describe(List<HumanBone> human, Il2CppReferenceArray<SkeletonBone> skeleton)
    {
        return new HumanDescription
        {
            human = new Il2CppReferenceArray<HumanBone>(human.ToArray()),
            skeleton = skeleton,
            m_ArmTwist = .5f, m_ForeArmTwist = .5f, m_UpperLegTwist = .5f, m_LegTwist = .5f,
            m_ArmStretch = .05f, m_LegStretch = .05f, m_GlobalScale = 1f,
            m_SkeletonHasParents = true
        };
    }

    internal static SkeletonBone Joint(Transform node, string parent) => new()
    {
        name = node.name, parentName = parent, position = node.localPosition,
        rotation = node.localRotation, scale = node.localScale
    };

    private static HumanBodyBones HumanBone(BoneSlot slot)
    {
        if (slot >= BoneSlot.LeftHandThumb1)
            return HumanBodyBones.LeftThumbProximal + (slot - BoneSlot.LeftHandThumb1);
        return slot switch
        {
            BoneSlot.LeftUpLeg => HumanBodyBones.LeftUpperLeg,
            BoneSlot.RightUpLeg => HumanBodyBones.RightUpperLeg,
            BoneSlot.LeftLeg => HumanBodyBones.LeftLowerLeg,
            BoneSlot.RightLeg => HumanBodyBones.RightLowerLeg,
            BoneSlot.LeftArm => HumanBodyBones.LeftUpperArm,
            BoneSlot.RightArm => HumanBodyBones.RightUpperArm,
            BoneSlot.LeftForeArm => HumanBodyBones.LeftLowerArm,
            BoneSlot.RightForeArm => HumanBodyBones.RightLowerArm,
            _ => Enum.Parse<HumanBodyBones>(slot.ToString())
        };
    }
}
