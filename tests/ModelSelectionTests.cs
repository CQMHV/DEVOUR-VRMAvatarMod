// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.UI;
using Devour.VRMAvatarMod.Rendering;

internal static class ModelSelectionTests
{
    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        var released = new List<string>();
        var cache = new PreviewCache<int, string>(2, 5, released.Add);
        cache.Put(1, "first", 2);
        cache.Put(2, "second", 2);
        cache.Put(1, cache.Take(1), 2);
        cache.Put(3, "third", 2);
        check(cache.Take(2) == null && released.SequenceEqual(new[] { "second" }), "evict least recently parked rig");
        cache.Put(4, "large", 4);
        cache.Put(5, "oversize", 6);
        check(cache.Take(4) == "large" && released.Count == 4, "byte budget and oversized archive bypass");
        cache.Put(1, "rig", 1);
        cache.Clear();
        cache.Clear();
        check(released.Count == 5 && cache.Take(1) == null, "release idle rigs exactly once");
        var gate = new CinemaCadence();
        check(gate.Due(0, false, false) && !gate.Due(10, false, false) && gate.Due(10, false, true)
            && !gate.Due(10.01f, true, false) && gate.Due(10.04f, true, false), "pause, scrub and resume");
        int draws = 0;
        gate = default;
        for (int i = 0; i < 120; i++) if (gate.Due(i / 120f, true, false)) draws++;
        check(draws == 30, "cinema at 30 fps on 120 Hz display");
        var specific = new MonsterOutfits("", "", new Dictionary<Target, string> { [Target.Inmate] = "model" });
        check(specific.Uses(Target.Demon) && !specific.Uses(Target.Boss) && !specific.Uses(Target.Offering) &&
            !default(MonsterOutfits).Uses(Target.Demon), "scan only categories with replacements including individual overrides");
        check(Cue.SampleTime(5, 0, true) == 0 && Cue.SampleTime(5, 0, false) == 0 &&
            Cue.SampleTime(-1, 1, false) == 0, "static director poses and negative preroll");
        check(Interaction.All.Length == 14, "all paired actions");
        foreach (var action in Interaction.All)
        {
            var lengths = action.BodyClips.Select(_ => 1f).ToArray();
            var atContact = action.BodyAt(action.Contact, lengths);
            check(action.BodyClips[atContact.Index] == action.Victim && atContact.Time == 0 &&
                !action.BodyClips.Contains(action.SocketClip), $"contact {action.Monster}");
            check(action.BodyAt(100, lengths).Index == lengths.Length - 1, "final phase");
            if (action.Contact > 0)
                check(!action.Attached(0) && action.Attached(action.Contact) &&
                    action.BodyAt(0, lengths) == (0, 0f) && action.Before != null, "seek before pickup");
            if (action.Map == Target.Zara)
                check(action.SocketClip == "ZaraPlayerPickedUp" && action.Anchor == Interaction.Socket &&
                    action.Controller == "ZaraKnockoutPlayer" && action.Placement(0) == new VictimPose(.156f, .046f, .737f),
                    "spider socket independent of victim animation");
        }
        var sam = Interaction.All.Single(a => a.Map == Target.Sam);
        var town = IdleProfile.PlayerScene(new PreviewSequence(sam.Scene, sam), 0, true);
        check(Interaction.NeckLook == (1f, 0f, 0f), "town look IK leaves eyes and body alone");
        foreach (bool paired in new[] { false, true })
        {
            var sequence = PreviewSequence.For(Target.Sam).Single(s => s.Action == sam);
            var pose = IdleProfile.PlayerScene(sequence, 0, paired);
            check(pose.Together == paired && sam.NeedsRig && pose.Partner().Clip == sam.Monster &&
                pose.ExpressionAt(Interaction.NeckBreak) == PlayerFace.Closed &&
                pose.ExpressionAt(0) == PlayerFace.Frightened, "town execution can rewind with or without visible Sam");
        }
        check(sam.Anchor == "Ragdoll Anchor" && sam.Placement(1.02f) ==
            new VictimPose(.084f, -1.371f, .276f, 16.723f, -154.714f, 1.028f) &&
            sam.Placement(0) != sam.Placement(1.02f), "town victim root follows ragdoll socket");
        check(town.ExpressionAt(4) == PlayerFace.Closed && town.ExpressionAt(3.99f) == PlayerFace.Frightened,
            "town neck break rewinds independently of attachment");
        check(!sam.TurnsHead(MathF.BitDecrement(Interaction.NeckBreak)) &&
            sam.TurnsHead(Interaction.NeckBreak) && sam.TurnsHead(5) && !sam.TurnsHead(1),
            "rewind neck IK independently of contact");
        var bat = Interaction.All.Single(a => a.BatAttack);
        check(bat.Attached(4) && !bat.Attached(Interaction.FirstHit) && bat.Attached(2) &&
            !bat.BatVisible(1) && bat.BatVisible(3) && !bat.BatVisible(11), "bat and release event rewind");
        check(Interaction.All.Count(a => float.IsFinite(a.Release)) == 3 &&
            Interaction.All.Where(a => a.Map == Target.April).All(a => a.Release == Interaction.Drop) &&
            Interaction.All.Single(a => a.Monster == "KnockoutFire1").NeedsRig == false,
            "only two manor deaths and carnival bat have physics");
        check(Interaction.FallFrame(-1) == 0 && Interaction.FallFrame(0) == 0 &&
            Interaction.FallFrame(Interaction.SecondHit - Interaction.FirstHit) == 75, "fixed time sampling");
        var slaughter = Interaction.All.Single(a => a.Monster == "KillSequence_InPlace");
        check(slaughter.BodyAt(2, [1, 1, 3]) == (2, 0f) && slaughter.BodyAt(1, [1, 1, 3]) == (1, 0f),
            "slaughterhouse stumble, transition and ground");
        var transport = new PreviewPlayback();
        transport.Start(PreviewScene.Defeat, 20, 0);
        transport.Seek(.45f);
        transport.ResumeAfterLoad(15);
        check(transport.Advance(16) && transport.Position == 9 && !transport.Running, "paused seat change");
        transport.Toggle(16);
        transport.ResumeAfterLoad(38);
        check(transport.Advance(39) && transport.Position == 10 && transport.Running, "exclude partner load time");
        check(Ending.IsSpawnMarker("FirstAidSpawnPoint") && Ending.IsSpawnMarker("BatterySpawnPoint (2)") &&
            !Ending.IsSpawnMarker("Spawn Points") && !Ending.IsSpawnMarker("Battery"), "exclude placement meshes only");
        foreach (var ending in Ending.All)
        {
            string[] arrivals = ending.Director switch
            {
                "Fail Ending 3" => ["DemonsCrawlToPlayers"],
                "Inn Cave Fail Ending" => ["SpidersCrawlToPlayers"],
                "Fail Ending 2" => ["WalkToCage"],
                "Asylum Morgue Fail Ending" => ["EnableBehaviorTree"],
                "Inn Win Ending" => ["FirstSpiderAttackZara", "SpidersAttackZara"],
                "Slaughterhouse Boar Fail Ending" => [null],
                _ => []
            };
            check(ending.HasCrawl == (ending.Director is "Fail Ending 3" or "Inn Cave Fail Ending"), "crawl signal");
            check(ending.NeedsNavigation == (arrivals.Length != 0), "navigation scope " + ending.Director);
            if (arrivals.Length > 0)
                for (int index = 0; index < 4; index++)
                    check(ending.ArrivalSignal(index) == arrivals[Math.Min(index, arrivals.Length - 1)], "authored arrival cue");
            int capacity = ending.Players.Length;
            check(ending.PlayerCount(0) == 1 && ending.PlayerCount(10) == capacity &&
                ending.NextCount(capacity) == 1, "CG capacity and count wrap");
            for (int count = 1; count <= capacity; count++)
            {
                check(ending.ArrivalCount(4, count) ==
                    (ending.Director == "Slaughterhouse Boar Fail Ending" ? count : 4), "boars follow occupied seats");
                check(ending.NextCount(count) == (count == capacity ? 1 : count + 1), "CG player selector");
                for (int i = -1; i <= capacity; i++)
                    check(ending.Includes(i, count) == (i >= 0 && i < count), "only occupied CG tracks");
            }
            int mapIndex = ending.BuildIndex;
            check(mapIndex is >= 1 and <= 7 && ending.CanScreen(0, false, false, false) &&
                ending.CanScreen(mapIndex, true, true, true), "menu and corresponding solo map");
            check(!ending.CanScreen(0, true, false, false) && !ending.CanScreen(0, false, false, true) &&
                !ending.CanScreen(mapIndex, true, false, true) && !ending.CanScreen(mapIndex + 1, true, true, true),
                "exclude lobbies, duplicate map, multiplayer and other maps");
            for (int seat = 0; seat < ending.Players.Length; seat++)
                check(ending.TrackSeat($"Player {seat+1}") == seat && ending.TrackSeat($"Player Track {seat+1}") == seat &&
                    ending.MatchesSeat($"Player {seat+1} Dead Position", seat) &&
                    !ending.MatchesSeat($"Player {seat+2} Position", seat), "CG player binding");
            check(ending.CameraEnd > 16 && ending.Duration >= ending.CameraEnd, ending.Director);
            foreach (var endingTrack in ending.Players.Select(p => p.Clips).Append(ending.Monster))
            {
                check(endingTrack.All(c => c.End <= ending.Duration), "common end " + ending.Director);
                for (int i = 1; i < endingTrack.Length; i++)
                {
                    float start = endingTrack[i].Start, end = endingTrack[i - 1].End;
                    if (end - start < .001f) continue;
                    check(Cue.BlendAt(endingTrack, end) == (i, 1f) &&
                        Math.Abs(Cue.BlendAt(endingTrack, (start + end) / 2).Weight - .5f) < .001f &&
                        Cue.BlendAt(endingTrack, start) == (i, 0f), "seek across blend " + ending.Director);
                }
            }
        }
        var playerPose = new PoseChoice(Target.Player);
        check(playerPose.Selected == null, "scenario preview starts standing");
        check(Ending.All.Length == 28 && Ending.All.Count(e => e.Monster.Length > 0) == 23, "director coverage");
        foreach (var map in PreviewSequence.Maps)
        {
            var choices = PreviewSequence.For(map);
            check(choices.Length <= 8 && choices.Count(c => c.Scene == PreviewScene.Defeat) == 3 &&
                choices.Count(c => c.Scene == PreviewScene.Victory) == 1, $"map options {map}");
            foreach (var choice in choices)
            {
                for (int seat = 0; seat < choice.Seats; seat++)
                {
                    playerPose.Choose(choice, seat);
                    var profile = playerPose.Selected.Value;
                    check(profile.Slot == Target.Player && profile.Together == choice.Paired &&
                        profile.Seat == seat && profile.Clip.Length > 0, $"player track {map} {seat}");
                    if (choice.Ending != null)
                        check(!choice.Paired && !profile.Together && profile.Track == choice.Ending.Players[seat].Clips,
                            "CG character preview only shows the selected player");
                    if (choice.Paired) check(profile.Partner().Slot == map, $"partner {map}");
                    if (choice.Ending != null)
                    {
                        var cues = profile.Track;
                        check(cues.Length > 0 && cues.All(c => c.Id > 0 && c.Duration > 0 && c.Speed > 0) &&
                            cues.SequenceEqual(cues.OrderBy(c => c.Start)), "timeline cues");
                        check(Cue.IndexAt(cues, -1) == 0 && Cue.IndexAt(cues, cues.Last().End) == cues.Length - 1,
                            "seek track endpoints");
                    }
                    var expected = choice.Scene switch
                    {
                        PreviewScene.Grab or PreviewScene.Carry => PlayerFace.Frightened,
                        PreviewScene.Defeat or PreviewScene.Execution => PlayerFace.Closed,
                        _ => PlayerFace.Normal
                    };
                    check(profile.Expression == expected, $"face for {choice.Scene}");
                    playerPose.Choose(choice, seat, false);
                    check(!playerPose.Selected.Value.Together, "isolate player");
                }
            }
        }
        playerPose.Choose(new(PreviewScene.Idle));
        check(playerPose.Selected == IdleProfile.Choices(Target.Player).Single(), "return to normal idle");
        playerPose.Stand();
        check(playerPose.Selected == null, "clear scenario");
        var monsterPose = new PoseChoice(Target.Zara);
        monsterPose.Choose(PreviewSequence.For(Target.Anna)[1]);
        check(monsterPose.Selected == null, "no player scenes on monsters");

        var history = new EndingFrames<int>();
        int captured = 0;
        int Capture(int index)
        {
            check(index == captured++, "physics advances exactly once per step");
            return index;
        }
        float Elapsed(int frame) => (frame + .25f) * Interaction.Step;
        foreach (int frame in new[] { 0, 2, 186, 186, 184, 0, 185, 191, 17 })
            check(history.At(Elapsed(frame), Capture) == frame, "seek selects the original physics snapshot");
        check(captured == 192 && history.Count == captured, "rewind never repeats a rope cut");
        foreach (var film in Ending.All)
        {
            var key = (film.Map, film.Number);
            check(film.HasPhysics == (key is (Target.Sam, 3 or 1) or (Target.April, 0 or 2) or (Target.Kai, 1)),
                "isolated physics " + film.Director);
            check(film.RagdollTime.HasValue == (key is (Target.Sam, 3) or (Target.April, 2)),
                "ragdoll scope " + film.Director);
            if (film.RagdollTime is { } at)
                check(at > 0 && at < film.Duration && Math.Abs(at - (film.Map == Target.Sam ? 1 : 6.13333f)) < .001f,
                    "ragdoll release " + film.Director);
        }
        check(Ending.All.Single(e => e.ManorStrike).Director == "Manor Win Ending", "only manor victory releases April");
        check(Ending.VeilLift(15, -.1f) == 15 && Ending.VeilLift(15, 0) == 15 &&
            Ending.VeilLift(15, .25f) == 9 && Ending.VeilLift(15, .5f) == 3 &&
            Ending.VeilLift(15, 5) == 3 && Ending.VeilLift(15, -1) == 15, "veil force follows strike and rewind");
        var mirror = Ending.All.Single(e => e.Map == Target.April && e.Number == 3).Players.Single().Clips;
        check(mirror[Cue.IndexAt(mirror, 0)].Name == "PlayerTrappedMirror" && mirror[1].TimeAt(0) == 4,
            "mirror actual motion takes precedence over simultaneous setup key");
        var track = new PreviewPlayback();
        track.Start(PreviewScene.Idle, 2, 10);
        check(track.Advance(10) && track.Loop && track.Running, "start playback");
        check(!track.Advance(10.5f) && track.Position == .5f, "unscaled playback");
        track.Toggle(10.5f);
        track.Advance(50);
        check(!track.Running && track.Position == .5f, "pause freezes time");
        track.Seek(.75f);
        check(track.Advance(50) && track.Position == 1.5f && !track.Running, "seek pauses and resets springs");
        track.Toggle(50);
        check(track.Advance(51) && track.Position == .5f, "loop retains excess time");
        track.Loop = false;
        track.Advance(55);
        check(!track.Running && track.Position == 2, "stop at last frame");
        track.Toggle(56);
        check(track.Running && track.Position == 0 && !track.Loop, "replay");
        track.Seek(2);
        track.Seek(float.NaN);
        check(!track.Running && track.Position == 2, "bound timeline and reject invalid input");
        track.Seek(-1);
        check(track.Position == 0, "clamp before start");
        track.Start(PreviewScene.Grab, 5, 60);
        check(track.Running && !track.Loop && track.Duration == 5 && track.Position == 0, "change clip");

        foreach (var scene in new[] { PreviewScene.Grab, PreviewScene.Execution, PreviewScene.Victory, PreviewScene.Defeat })
        {
            track.Loop = true;
            track.Start(scene, 2, 0);
            track.Advance(3);
            track.Advance(10);
            check(!track.Loop && !track.Running && track.Position == 2, $"hold final pose {scene}");
            track.Loop = true;
            track.Toggle(10);
            track.Advance(12.5f);
            check(track.Loop && track.Running && track.Position == .5f, $"explicit repeat {scene}");
        }
        foreach (var scene in new[] { PreviewScene.Idle, PreviewScene.Carry, PreviewScene.Crawl })
        {
            track.Loop = false;
            track.Start(scene, 2, 0);
            track.Advance(2.5f);
            check(track.Loop && track.Running && track.Position == .5f, $"continuous motion {scene}");
        }

        foreach (var slot in Enum.GetValues<Target>())
        {
            var stock = new ModelSelection(catalog, slot, "");
            check(stock.UsesStock(""), $"stock scope {slot}");
            check((stock.PreviewPose(null)?.Standing == true) == (slot == Target.Player),
                $"only the original player stands {slot}");
            if (slot == Target.Player)
            {
                check(stock.PreviewPose(null)?.Prefab == "SurvivalCultist" &&
                    IdleProfile.RobeKey == "Characters/Cultist/Robe", "player robe and skeleton");
                foreach (var map in PreviewSequence.Maps)
                    foreach (var scenario in PreviewSequence.For(map))
                    {
                        var profile = IdleProfile.PlayerScene(scenario, scenario.Seats - 1, true);
                        check(stock.PreviewPose(profile) == profile && !profile.Standing,
                            $"preserve original player seat, motion and partner {map}");
                    }
            }
            if (stock.Individual)
            {
                check(!stock.UsesStock("missing"), $"inherited missing VRM stays missing for {slot}");
                stock.Stock();
                check(stock.UsesStock("custom"), $"explicit original overrides custom for {slot}");
            }
            stock.Choose(catalog.Models[0]);
            check(stock.PreviewPose(null) == null, $"VRM standing pose {slot}");
            check(!stock.UsesStock(""), $"VRM never reveals original for {slot}");
            var pose = new PoseChoice(slot);
            check(pose.Selected == null, $"standing before explicit opt-in for {slot}");
            var expected = slot switch
            {
                Target.Boss => 7, Target.Demon => 4, _ => 1
            };
            var options = IdleProfile.Choices(slot);
            check(options.Length == expected && options.Select(o => o.Slot).Distinct().Count() == expected,
                $"unique idle targets for {slot}");
            foreach (var profile in options)
            {
                pose.Step(1);
                check(pose.Selected == profile && (profile.Slot == slot ||
                    MonsterOutfits.Category(profile.Slot) == slot), $"category scope {slot} {profile.Slot}");
            }
            pose.Step(1);
            check(pose.Selected == options[0], "wrap forward");
            pose.Step(-1);
            check(pose.Selected == options[^1], "wrap backward");
            pose.Stand();
            check(pose.Selected == null, "return to standing");
        }
        check(IdleProfile.Choices(Target.Zara).Single().Controller == "AzazelZaraHuman" &&
            IdleProfile.Choices(Target.Doll).Single().Clip == "CreepyDollIdle" &&
            IdleProfile.Choices(Target.Player).Single().Controller == "PlayerControllerNew", "role-specific sources");
        check(IdleProfile.IncludePart(Target.Zara, "Hair-Transparent", "Human Form") &&
            !IdleProfile.IncludePart(Target.Zara, "Hair-Transparent", "Spider Form"), "only human Zara hair");
        check(IdleProfile.IncludePart(Target.Doll, "Head", "SurvivalDoll") &&
            IdleProfile.IncludePart(Target.Doll, "LeftEye_Low", "Eyes") &&
            !IdleProfile.IncludePart(Target.Doll, "Head_LOD1", "SurvivalDoll"), "original offering head and eyes");
        check(IdleProfile.IncludePart(Target.Inmate, "LOD0", "Wheel") &&
            !IdleProfile.IncludePart(Target.Inmate, "LOD2", "Wheel"), "wheelchair highest detail only");
        check(MathF.Abs(StockFrame.Headroom(2, 1.5f) - .53f) < .0001f &&
            StockFrame.Headroom(2, 1.5f) == StockFrame.Headroom(1, .75f) &&
            StockFrame.Headroom(1, 1.1f) > 0, "VRM headroom accounts for model scale and tall hair");
        foreach (var (slot, head, depth) in new[] {
            (Target.Sam, 1.85f, -.08f), (Target.Nathan, 1.98f, -.02f),
            (Target.Kai, 2.58f, 0f), (Target.Doll, .58f, .01f), (Target.Corpse, .83f, -.6f) })
        {
            var frame = new StockFrame();
            frame.Include(new(float.NaN, 0, 0));
            frame.Include(new(0, head, depth));
            frame.Include(new(0, 0, 0));
            check(frame.Center.y == head / 2 && frame.Center.z == depth / 2 &&
                frame.Center.y + .42f < StockFrame.HalfHeight, $"stock skeleton centered with headroom {slot}");
        }
        var empty = new Catalog();
        var draft = new ModelSelection(empty, Target.Doll, "");
        check(draft.Following && draft.Effective("toy") == "toy" && draft.Card(0) == null, "empty inherited");
        draft.Stock();
        check(draft.Choice == MonsterOutfits.Original && draft.Effective("toy") == "" &&
            draft.CanApply(empty, "", false, false), "stock even with no files");
        draft.Follow();
        check(!draft.CanApply(empty, "", false, false), "no change");
        var player = new ModelSelection(catalog, Target.Player, "");
        var item = catalog.Models[0];
        player.Choose(item);
        check(!player.Following && player.Choice == item.ModelId && player.CanApply(catalog, "", false, true),
            "choose by ID");
        check(!player.CanApply(catalog, "", false, false) && !player.CanApply(catalog, "", true, true) &&
            !player.CanApply(empty, "", false, true) && !player.CanApply(catalog, "other", false, true),
            "block pending, failed, stale catalog or changed selection");
        check(new ModelSelection(catalog, Target.Player, "").Original, "leaving discards draft");
        var missing = new ModelSelection(catalog, Target.Corpse, "missing");
        check(missing.Effective("x") == "missing" && !missing.CanApply(catalog, "missing", false, true),
            "missing is never silently cleared");
        missing.Follow();
        check(missing.CanApply(catalog, "missing", false, false) && missing.Effective("x") == "x",
            "inherit even if category file missing");
        var many = new Catalog();
        for (int i = 0; i < 7; i++) many.Models.Add(item);
        var pages = new ModelSelection(many, Target.Boss, "");
        pages.Move(2);
        check(pages.Pages == 2 && pages.Page == 1 && pages.Card(0) == item && pages.Card(1) == null,
            "last page and blank cells");
        pages.Move(-3);
        check(pages.Page == 0 && pages.Card(-1) == null && pages.Card(6) == null, "bounded page");
    }
}
