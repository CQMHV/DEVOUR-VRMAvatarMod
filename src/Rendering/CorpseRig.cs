// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// The game drives a Generic rig. Build a separate Humanoid from the prefab
// rest pose and keep its exact transform hierarchy alive for the pose reader.
internal sealed class CorpseRig : IDisposable
{
    public readonly Avatar Avatar;
    public readonly Transform Root;
    public readonly float Scale;
    public readonly CorpsePose Pose;

    private CorpseRig(Avatar avatar, Transform root, float scale, CorpsePose pose)
    {
        Avatar = avatar;
        Root = root;
        Scale = scale;
        Pose = pose;
    }

    private static string JointName(string name) => name.StartsWith("mixamorig", StringComparison.Ordinal)
        ? name[9..].TrimStart(':', '_') : "";

    public static Transform Hips(Animator rig) => rig.GetComponentsInChildren<Transform>(true)
        .FirstOrDefault(t => JointName(t.name) == "Hips");

    internal static CorpseRig Build(Animator live, Transform animatedRoot)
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
            var pose = new CorpsePose();
            void Copy(Transform source, Transform parent, Transform animatedParent)
            {
                var animated = animatedParent.Find(source.name);
                if (!animated) throw new InvalidDataException("Missing corpse joint: " + source.name);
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
                {
                    pose.Bind(animated, node);
                    human.Add(new HumanBone { m_BoneName = node.name, m_HumanName = names[(int)bone],
                        limit = new HumanLimit { m_UseDefaultValues = 1 } });
                }
                for (int i = 0; i < source.childCount; i++)
                {
                    var child = source.GetChild(i);
                    if (child == hip || hip.IsChildOf(child) || JointName(child.name).Length > 0)
                        Copy(child, node, animated);
                }
            }
            var first = hip;
            while (first.parent && first.parent != prefab.transform) first = first.parent;
            Copy(first, root.transform, animatedRoot);
            if (human.Count < 15) throw new InvalidDataException("Incomplete corpse skeleton.");
            avatar = PoseHandle.Build(root, AvatarDefinition.Describe(human,
                new Il2CppReferenceArray<SkeletonBone>(skeleton.ToArray())));
            var animator = root.AddComponent<Animator>();
            animator.avatar = avatar;
            root.SetActive(true);
            animator.Rebind();
            float scale = animator.humanScale;
            if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid corpse scale.");
            // The probe only measures humanScale. It must never animate or reset the sampled joints.
            animator.enabled = false;
            return new CorpseRig(avatar, root.transform, scale, pose);
        }
        catch
        {
            Object.Destroy(root);
            if (avatar) Object.Destroy(avatar);
            throw;
        }
    }

    private Quaternion sourceArm, sourceLeg, targetArm, targetLeg;
    private float start = -1, sourcePeak, targetPeak;
    private Vector3 origin;
    private bool reported;
    private Transform arm, leg;

    // One short observation per instance. A moving root alone does not prove
    // that the Generic clip or the retargeted limbs are actually moving.
    public void Observe(Animator animator, Transform vrmArm, Transform vrmLeg)
    {
        if (reported) return;
        if (start < 0)
        {
            arm = Pose.Joint("mixamorig:LeftArm");
            leg = Pose.Joint("mixamorig:LeftUpLeg");
            if (!arm || !leg) { reported = true; return; }
            start = Time.unscaledTime;
            origin = animator.transform.position;
            sourceArm = arm.localRotation;
            sourceLeg = leg.localRotation;
            targetArm = vrmArm.localRotation;
            targetLeg = vrmLeg.localRotation;
            return;
        }
        sourcePeak = Mathf.Max(sourcePeak, Mathf.Max(Quaternion.Angle(sourceArm, arm.localRotation),
            Quaternion.Angle(sourceLeg, leg.localRotation)));
        targetPeak = Mathf.Max(targetPeak, Mathf.Max(Quaternion.Angle(targetArm, vrmArm.localRotation),
            Quaternion.Angle(targetLeg, vrmLeg.localRotation)));
        float distance = (animator.transform.position - origin).magnitude;
        float duration = Time.unscaledTime - start;
        if (duration < 2 || distance < .4f && duration < 8) return;
        reported = true;
        Plugin.Logger.LogInfo(FormattableString.Invariant(
            $"[CorpsePose] rig={animator.GetInstanceID()} t={duration:F2} moved={distance:F2} sourceDegrees={sourcePeak:F2} vrmDegrees={targetPeak:F2} enabled={animator.enabled} culling={animator.cullingMode}"));
    }

    public void Dispose()
    {
        if (Root) Object.Destroy(Root.gameObject);
        if (Avatar) Object.Destroy(Avatar);
    }
}
