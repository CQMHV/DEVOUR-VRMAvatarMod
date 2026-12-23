// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

// Both sides use the identical Mixamo hierarchy. Keep the scene placement on
// the original actor. Only Unity's Humanoid solver transfers the pose to VRM.
internal sealed class CorpsePose
{
    private readonly List<(Transform Source, Transform Copy)> joints = new();

    public void Bind(Transform source, Transform copy)
    {
        if (!source || !copy || source.name != copy.name)
            throw new InvalidDataException("Corpse joint mismatch: " + copy?.name);
        joints.Add((source, copy));
    }

    public Transform Joint(string name) => joints.FirstOrDefault(j => j.Source.name == name).Source;

    public void Capture()
    {
        foreach (var (source, copy) in joints)
        {
            copy.localPosition = source.localPosition;
            copy.localRotation = source.localRotation;
        }
    }
}
