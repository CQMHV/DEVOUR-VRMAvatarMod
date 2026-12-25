// SPDX-License-Identifier: AGPL-3.0-only
using Devour;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;

namespace UnityEngine.Playables
{
    internal enum PlayState { Paused, Playing }
    internal class PlayableDirector : Behaviour { public PlayState state; }
}

internal class IntroDirectorController : Behaviour { }
internal class ManorDeadRealmTrigger : Behaviour { public bool IsInDeadRealm; }
internal class NolanBehaviour : Behaviour
{
    internal class Ability { public bool Active, IsActive; }
    public Survival m_Survival;
    public Ability crawlAbility = new(), purgatoryState = new();
    public bool jumpScareActive, inputDisabledFromKnockout, Carried, Held;
    public bool IsBeingCarried() => Carried;
    public bool IsBeingHeld() => Held;
}

internal static class ViewTests
{
    internal static void Run(Action<bool,string> check)
    {
        var held = new NolanBehaviour { Held = true };
        check(FacePlayer.Live(held) == PlayerFace.Normal,
            "no capture reaction in lobby");
        held.m_Survival = new Survival();
        check(FacePlayer.Live(held) == PlayerFace.Frightened,
            "held player reacts before the substitute body appears");
        held.crawlAbility.IsActive = true;
        check(FacePlayer.Live(held) == PlayerFace.Normal,
            "crawl takes precedence over stale held state");
        var game = new Survival { m_endingCamera = new Camera(), m_IntroDirector = new(),
            m_failEnding1 = new() { name = "A" }, m_failEnding2 = new() { name = "B" },
            m_failEnding3 = new() { name = "C" }, m_winEnding = new() { name = "D" },
            m_winEndingDialogue = new() { name = "E" }, ManorDeadRealmTrigger = new() };
        var player = new NolanBehaviour();
        var main = new Camera();
        var scare = new Camera();
        scare.gameObject.Component = new JumpScare();
        var body = new Camera();
        body.gameObject.Component = new KnockoutRagdoll();
        var drop = new Camera();
        game.m_Azazel = new() { Component = new AzazelNathanBehaviour { dropPlayerCamera = drop.gameObject } };
        check(ViewContext.Resolve(drop, game, player) == new ViewContext(ShotKind.Attack, true),
            "detached Nathan camera after scare without carry flags");
        check(!ViewContext.Resolve(main, game, player).Staged, "boss present does not stage gameplay");
        var carried = new Camera();
        game.m_Azazel.Component = new SurvivalAzazelBehaviour { knockoutRagdoll = new() { ragdollCamera = carried.gameObject } };
        check(ViewContext.Resolve(carried, game, player).Staged, "detached carried camera");
        check(!ViewContext.Resolve(drop, game, player).Staged, "previous drop camera released");
        var april = new Camera();
        april.gameObject.Component = new AzazelAprilBehaviour();
        check(ViewContext.Resolve(april, game, player).Staged, "boss-owned drop shot");
        for (int i = 0; i < 128; i++)
        {
            bool Flag(int bit) => (i & (1 << bit)) != 0;
            player.crawlAbility.IsActive = Flag(0);
            player.inputDisabledFromKnockout = Flag(1);
            player.Held = Flag(2);
            player.Carried = Flag(3);
            player.jumpScareActive = Flag(4);
            game.Scare = Flag(5);
            game.m_startingToPlayFailEnding = Flag(6);
            var shot = ViewContext.Resolve(main, game, player);
            var expected = (i & 62) != 0 ? ShotKind.Attack : Flag(0) ? ShotKind.Downed : ShotKind.Gameplay;
            check(shot.Kind == expected && !shot.Cinematic && shot.Orbit == (expected != ShotKind.Gameplay),
                "player input and staged flags " + i);
            check(ViewContext.Resolve(scare, game, player).Staged && ViewContext.Resolve(body, game, player).Orbit,
                "dedicated actor camera " + i);
            check(ViewContext.Resolve(game.m_endingCamera, game, player).Cinematic, "ending camera " + i);
        }
        game.m_activeEnding = new GameObject { name = "B(Clone)" };
        var timeline = new Camera();
        timeline.transform.parent = game.m_activeEnding.transform;
        check(ViewContext.Resolve(timeline, game, null).Kind == ShotKind.Defeat, "ending actor hierarchy");
        check(ViewContext.Resolve(scare, game, player).Kind == ShotKind.Attack, "simultaneous shake camera");
        game.m_activeEnding = game.m_winEnding;
        check(ViewContext.Resolve(main, game, null).Kind == ShotKind.Victory, "winning director");
        game.m_activeEnding = null;
        game.m_IntroDirector.state = UnityEngine.Playables.PlayState.Playing;
        check(ViewContext.Resolve(main, game, player).Kind == ShotKind.Intro, "opening director");
        game.m_IntroDirector.state = UnityEngine.Playables.PlayState.Paused;
        game.Scare = false;
        player = new NolanBehaviour();
        player.purgatoryState.Active = true;
        check(ViewContext.Resolve(main, game, player).Kind == ShotKind.Otherworld, "purgatory");
        player.purgatoryState.Active = false;
        game.ManorDeadRealmTrigger.IsInDeadRealm = true;
        check(ViewContext.Resolve(main, game, player).Kind == ShotKind.Otherworld, "dead realm");
    }
}
