// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Rendering;

internal enum MonsterRole { None, Boss, Demon }

internal static class MonsterSceneRole
{
    // Avatar asset names are shared by numbered clones and their jump-scare rigs.
    public static MonsterRole Identify(string avatar, bool humanoid) => !humanoid ? MonsterRole.None : avatar switch
    {
        "AnnaNewAvatar" or "AzazelMollyAvatar" or "AzazelZaraHumanAvatar" or
        "SamLeatherJacketAvatar" or "AzazelNathanAvatar" or "AzazelAprilAvatar" or
        "AzazelKaiAvatar" => MonsterRole.Boss,
        "CultistNewAvatar" or "CultistLightAvatar" or "InmateLPAvatar" or "GhostAvatar" => MonsterRole.Demon,
        _ => MonsterRole.None
    };

    // Rigid horn meshes and Nathan's mask belong to the outfit. Keep held props visible.
    public static bool IsAccessory(string name) => name is "Group15835" or "Group15836" or "AzazelNathanMask";
}
