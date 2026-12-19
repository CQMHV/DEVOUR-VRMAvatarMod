// SPDX-License-Identifier: AGPL-3.0-only
using System.Runtime.InteropServices;
using Steamworks;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Multiplayer;

// The game owns Steam startup, shutdown and callbacks. Only poll its current lobby.
internal sealed class SteamRoom(IntPtr api, ulong lobby, ulong self, ulong[] members) : IRoom
{
    public ulong Lobby => lobby;
    public ulong Self => self;
    public IReadOnlyList<ulong> Members => members;

    public static SteamRoom Current()
    {
        var menu = Object.FindObjectOfType<Horror.Menu>();
        if (!menu || !menu.IsSteamLobbyIDValid()) return null;
        ulong room = menu.steamLobbyID.m_SteamID;
        ulong me = SteamUser.GetSteamID().m_SteamID;
        if (room == 0 || me == 0) return null;
        var handle = SteamAPI_SteamMatchmaking_v009();
        if (handle == IntPtr.Zero) throw new InvalidOperationException("Steam matchmaking unavailable.");
        int count = SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(handle, room);
        if (count is < 1 or > 250) return null;
        var ids = new ulong[count];
        for (int i = 0; i < count; i++)
            ids[i] = SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(handle, room, i);
        return new SteamRoom(handle, room, me, ids);
    }

    public string Read(ulong member)
    {
        var ptr = SteamAPI_ISteamMatchmaking_GetLobbyMemberData(api, Lobby, member, RoomSync.Key);
        return ptr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(ptr);
    }

    public void Publish(string model) =>
        SteamAPI_ISteamMatchmaking_SetLobbyMemberData(api, Lobby, RoomSync.Key, model);

    private const string Steam = "steam_api64";
    [DllImport(Steam, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr SteamAPI_SteamMatchmaking_v009();
    [DllImport(Steam, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(IntPtr api, ulong lobby);
    [DllImport(Steam, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(IntPtr api, ulong lobby, int index);
    [DllImport(Steam, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyMemberData(IntPtr api, ulong lobby, ulong user,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key);
    [DllImport(Steam, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void SteamAPI_ISteamMatchmaking_SetLobbyMemberData(IntPtr api, ulong lobby,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
}
