// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.UI;

// Clip names are scoped to the prefab's controller. Several maps have an "Idle1".
internal readonly record struct IdleProfile(Target Slot, string Prefab, string Controller, string Clip)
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
    public IdleProfile? Selected => index < 0 ? null : options[index];
    public bool Multiple => options.Length > 1;
    public void Stand() => index = -1;
    public void Step(int direction)
    {
        if (options.Length > 0)
            index = index < 0 ? 0 : (index + direction + options.Length) % options.Length;
    }
}
