// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Rendering;

internal static class BodyIdentity
{
    public static int Match((nint State, int Connection)[] players, nint state, int connection)
    {
        int match = -1;
        for (int i = 0; i < players.Length; i++)
        {
            if (state != 0 && players[i].State == state) return i;
            if (connection >= 0 && players[i].Connection == connection)
                match = match == -1 ? i : -2;
        }
        return match >= 0 ? match : -1;
    }
}

