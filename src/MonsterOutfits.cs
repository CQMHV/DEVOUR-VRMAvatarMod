// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod;

internal readonly record struct MonsterOutfits(string Boss, string Demon);

internal sealed class MonsterPolicy
{
    private nint connection;
    private bool played;
    public bool Guest => connection != 0;
    public bool Personal { get; private set; }

    public void Observe(nint server, bool inMatch, bool lobby)
    {
        if (server != connection || (played && lobby))
        {
            connection = server;
            Personal = false;
            played = false;
        }
        if (inMatch && !lobby) played = true;
    }

    public void Toggle()
    {
        if (Guest) Personal = !Personal;
    }

    public MonsterOutfits Choose(MonsterOutfits mine, MonsterOutfits host) =>
        Guest && !Personal ? host : mine;
}
