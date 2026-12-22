// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

internal readonly record struct ScaleSample(Vector3 Local, Vector3 World, Vector3 Hip, Vector3 Model)
{
    public bool ChangedFrom(ScaleSample previous) =>
        Changed(Local, previous.Local) || Changed(World, previous.World) ||
        Changed(Hip, previous.Hip) || Changed(Model, previous.Model);

    private static bool Changed(Vector3 a, Vector3 b) =>
        Different(a.x, b.x) || Different(a.y, b.y) || Different(a.z, b.z);

    private static bool Different(float a, float b) =>
        !a.Equals(b) && (!float.IsFinite(a) || !float.IsFinite(b) ||
            Math.Abs(a - b) >= Math.Max(.00001f, Math.Abs(b) * .01f));
}
