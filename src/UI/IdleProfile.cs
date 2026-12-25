// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Rendering;

namespace Devour.VRMAvatarMod.UI;

internal enum PreviewScene { Idle, Grab, Carry, Execution, Crawl, Victory, Defeat }

// Clip names are scoped to the prefab's controller. Several maps have an "Idle1".
internal readonly record struct IdleProfile(Target Slot, string Prefab, string Controller, string Clip,
    PreviewScene Scene = PreviewScene.Idle, string MotionController = null,
    PreviewSequence Sequence = null, int Seat = 0, bool Together = false, bool Standing = false)
{
    private static readonly IdleProfile[] Profiles =
    [
        new(Target.Player, "SurvivalCultist", "PlayerControllerNew", "MOB1_Stand_Relaxed_Idle_v2"),
        new(Target.Anna, "SurvivalAnnaNew", "DevourAnnaController", "Zombie_Idle_1_v2_Full"),
        new(Target.Molly, "SurvivalAzazelMolly", "AzazelMollyController", "Idle3"),
        new(Target.Zara, "AzazelZara", "AzazelZaraHuman", "ZaraHumanIdle"),
        new(Target.Sam, "AzazelSam", "AzazelSamController", "Idle1"),
        new(Target.Nathan, "AzazelNathan", "AzazelNathanController", "Idle1"),
        new(Target.April, "AzazelApril", "AzazelAprilController", "Idle"),
        new(Target.Kai, "AzazelKai", "AzazelKaiController", "Idle1_1"),
        new(Target.Cultist, "SurvivalDemon", "SurvivalDemonController", "Zombie_Crawl_Idle_2"),
        new(Target.Inmate, "SurvivalInmate", "SurvivalInmateController", "Inmate_Idle1_Idle1"),
        new(Target.Ghost, "Ghost", "GhostController", "MOB1_Stand_Relaxed_Idle_v2"),
        new(Target.Corpse, "Corpse", "CorpseController", "Idle1"),
        new(Target.Doll, "SurvivalDoll", "DollController", "CreepyDollIdle")
    ];

    internal static IdleProfile StandingPlayer => Profiles[0] with { Standing = true };
    internal const string RobeKey = "Characters/Cultist/Robe";

    // Keep the player skeleton even when the clip belongs to an enemy's
    // victim controller. Ending clips are player tracks, not entire directors.
    internal static IdleProfile PlayerScene(PreviewSequence sequence, int seat, bool together)
    {
        if (seat < 0 || seat >= sequence.Seats) throw new ArgumentOutOfRangeException(nameof(seat));
        var player = Profiles[0];
        if (sequence.Scene == PreviewScene.Idle) return player;
        string clip = sequence.Action?.Victim ?? sequence.Ending?.Players[seat].Clips[0].Name ?? "CrawlFwd";
        return player with { Scene = sequence.Scene, MotionController = sequence.Action?.Controller,
            Clip = clip, Sequence = sequence, Seat = seat, Together = together && sequence.Paired };
    }

    internal IdleProfile Partner()
    {
        var map = Sequence.Action.Map;
        return Choices(map).Single() with
        {
            Clip = Sequence.Action.Monster, Sequence = Sequence,
            Scene = Scene, MotionController = map == Target.Zara ? "AzazelZaraSpider" : null
        };
    }

    internal Cue[] Track => Sequence?.Ending?.Players[Seat].Clips;

    internal PlayerFace ExpressionAt(float seconds) =>
        Sequence?.Action is { } action && (action.Map == Target.Sam && !action.TurnsHead(seconds) ||
            action.BatAttack && seconds < Interaction.FirstHit) ? PlayerFace.Frightened : Expression;

    internal PlayerFace Expression => Scene switch
    {
        PreviewScene.Grab or PreviewScene.Carry => PlayerFace.Frightened,
        PreviewScene.Execution or PreviewScene.Defeat => PlayerFace.Closed,
        _ => PlayerFace.Normal
    };

    // Show only the highest detail geometry and Zara's human idle form.
    internal static bool IncludePart(Target slot, string name, string parent) =>
        !name.EndsWith("LOD1", StringComparison.Ordinal) && !name.EndsWith("LOD2", StringComparison.Ordinal) &&
        name is not ("MuzzleFlash" or "SantaHat") &&
        (slot != Target.Zara || parent == "Human Form");

    internal static IdleProfile[] Choices(Target slot) => Profiles.Where(p => p.Slot == slot ||
        (slot != Target.Player && p.Slot != Target.Player && MonsterOutfits.Category(p.Slot) == slot)).ToArray();
}

internal sealed class PoseChoice(Target slot)
{
    private readonly IdleProfile[] options = IdleProfile.Choices(slot);
    private int index = -1;
    private IdleProfile? scene;
    public IdleProfile? Selected => scene ?? (index < 0 ? null : options[index]);
    public void Choose(PreviewSequence value, int seat = 0, bool together = true)
    {
        if (options.Length != 1 || options[0].Slot != Target.Player) return;
        scene = IdleProfile.PlayerScene(value, seat, together);
    }
    public bool Multiple => options.Length > 1;
    public void Stand()
    {
        scene = null;
        index = -1;
    }
    public void Step(int direction)
    {
        scene = null;
        if (options.Length > 0)
            index = index < 0 ? 0 : (index + direction + options.Length) % options.Length;
    }
}
