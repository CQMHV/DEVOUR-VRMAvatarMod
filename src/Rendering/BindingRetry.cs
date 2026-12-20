// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.VRMAvatarMod.Rendering;

// One schedule per failed binding. Keep unrelated actors and loaded assets alive.
internal sealed class BindingRetry
{
    private float delay, next;
    public bool Waiting => Time.unscaledTime < next;

    public void Fail(string context, Exception error)
    {
        if (delay == 0) Plugin.Logger.LogWarning($"{context}: {error.GetType().Name}. Will retry.");
        delay = delay == 0 ? .25f : Math.Min(4f, delay * 2);
        next = Time.unscaledTime + delay;
    }
}
