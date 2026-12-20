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
    private static void Hook(string method, params object[] args) =>
        typeof(SceneBodies).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);

    private static int BodyCount => ((System.Collections.IDictionary)typeof(SceneBodies)
        .GetField("bodies", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count;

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

        var cut = new CutsceneCharacterLoader();
        var actor = cut.transform.Owner;
        void Cut(IPlayerState state) => Hook("Cutscene", cut, state, cut.transform);
        void BodyFrame() { Time.unscaledTime += .12f; SceneBodies.Animate(); }
        actor.gameObject.activeInHierarchy = false;
        Cut(remote.state);
        Time.unscaledTime += 16;
        BodyFrame();
        Expect(BodyCount == 1 && !actor.Visible, "delayed cutscene entrance survives the grab timeout");
        actor.gameObject.activeInHierarchy = true;
        Until(() => actor.Visible, BodyFrame);
        actor.gameObject.activeInHierarchy = false;
        BodyFrame();
        Expect(!actor.Visible, "hidden cutscene actor");
        actor.gameObject.activeInHierarchy = true;
        BodyFrame();
        Expect(actor.Visible && actor.Attempts == 1, "cutscene resumes without another outfit event");
        remote.Destroyed = true;
        local.state = new IPlayerState { Pointer = 3, ConnectionId = 5, PlayerId = "local" };
        SceneBodies.Remember(local, catalog.Find("studio.test"));
        Cut(new IPlayerState { Pointer = 2 });
        Until(() => actor.Visible, BodyFrame);
        Expect(actor.Visible, "ending preserves destroyed network player's choice");
        Cut(new IPlayerState { Pointer = 2, PlayerId = "stranger" });
        BodyFrame();
        Expect(BodyCount == 0 && !actor.Visible, "reused connection does not inherit another player's model");
        SceneManager.Handle++;
        Cut(new IPlayerState { Pointer = 2 });
        BodyFrame();
        Expect(BodyCount == 0 && !actor.Visible, "selection cannot cross a scene change");
        SceneBodies.Remember(local, catalog.Find("studio.test"));
        var carrier = new SurvivalAzazelBehaviour();
        Hook("Grab", carrier, local.entity);
        Until(() => carrier.knockoutRagdoll.animator.Visible, BodyFrame);
        Hook("Released", carrier);
        Expect(BodyCount == 0 && !carrier.knockoutRagdoll.animator.Visible, "released ragdoll is removed");
        SceneBodies.Clear();

        World.World.Clear();
        check(errors.Count == 0, string.Join(", ", errors));
    }
}
