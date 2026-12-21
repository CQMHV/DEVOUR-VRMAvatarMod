// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Rendering;

internal enum MonsterRole { None, Boss, Demon, Offering }

internal static class MonsterSceneRole
{
    // Avatar asset names are shared by numbered clones and their jump-scare rigs.
    public static Target? Slot(string avatar) => avatar switch
    {
        "AnnaNewAvatar" => Target.Anna,
        "AzazelMollyAvatar" => Target.Molly,
        "AzazelZaraHumanAvatar" => Target.Zara,
        "SamLeatherJacketAvatar" => Target.Sam,
        "AzazelNathanAvatar" => Target.Nathan,
        "AzazelAprilAvatar" => Target.April,
        "AzazelKaiAvatar" => Target.Kai,
        "CultistNewAvatar" or "CultistLightAvatar" => Target.Cultist,
        "InmateLPAvatar" => Target.Inmate,
        "GhostAvatar" => Target.Ghost,
        "CorpseAvatar" => Target.Corpse,
        "SK_Doll_01Avatar" => Target.Doll,
        _ => null
    };

    public static MonsterRole Identify(string avatar, bool humanoid) =>
        !humanoid || Slot(avatar) is not { } slot ? MonsterRole.None :
            slot == Target.Doll ? MonsterRole.Offering : MonsterOutfits.IsBoss(slot) ? MonsterRole.Boss : MonsterRole.Demon;

    // Rigid horn meshes and Nathan's mask belong to the outfit. Keep held props visible.
    public static bool IsAccessory(string name) => name is "Group15835" or "Group15836" or "AzazelNathanMask";
}
