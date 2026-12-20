// SPDX-License-Identifier: AGPL-3.0-only
using System.Reflection;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using Devour.VRMAvatarMod.Rendering;
using Photon.Bolt;
using UnityEngine;
using UnityEngine.SceneManagement;
using World = UnityEngine.Object;

internal static class SceneTests
{
    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        var errors = new List<string>();
        void Expect(bool ok, string name)
        {
            if (!ok) errors.Add(name);
            else check(true, name);
        }
        // Advance game time explicitly. Only the fixture's asynchronous disk read uses wall time.
        void Until(Func<bool> done, Action tick)
        {
            if (!SpinWait.SpinUntil(() => { tick(); return done(); }, 3000))
                throw new TimeoutException("Scene fixture did not load");
        }
        var local = new CharacterLoader();
        var remote = new CharacterLoader();
        World.World.Add(remote);
        remote.animator.Failures = 2;
        using var peers = new RemotePlayers();
        void Poll() { peers.Tick(catalog, "studio.test", local); peers.Animate(); }
        Until(() => remote.animator.Attempts > 0, Poll);
        Poll();
        Expect(remote.animator.Attempts == 1, "peer retry is throttled");
        Time.unscaledTime += .3f;
        Poll();
        Time.unscaledTime += .3f;
        Poll();
        Expect(remote.animator.Attempts == 2 && !remote.animator.Visible, "second failure increases retry delay");
        Time.unscaledTime += .3f;
        Poll();
        Expect(remote.animator.Visible && remote.animator.Attempts == 3, "same peer recovers");
        peers.Dispose();

        World.World.Clear();
        check(errors.Count == 0, string.Join(", ", errors));
    }
}
