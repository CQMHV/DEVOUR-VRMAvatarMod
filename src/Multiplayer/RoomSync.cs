// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using Devour.VRMAvatarMod.Models;

namespace Devour.VRMAvatarMod.Multiplayer;

internal interface IRoom
{
    ulong Lobby { get; }
    ulong Self { get; }
    IReadOnlyList<ulong> Members { get; }
    string Read(ulong member);
    void Publish(string model);
}

internal sealed class RoomSync
{
    public const string Key = "devour.vrm.avatar.1";
    private ulong lobby;
    private ulong self;
    private string published;
    private float retry;
    private readonly Dictionary<ulong, string> choices = new();

    public bool Poll(IRoom room, string active, float now)
    {
        choices.Clear();
        if (room == null || room.Lobby == 0 || room.Self == 0 ||
            !room.Members.Contains(room.Self))
        {
            lobby = self = 0;
            published = null;
            return false;
        }
        if (room.Lobby != lobby || room.Self != self)
        {
            lobby = room.Lobby;
            self = room.Self;
            published = null;
        }

        string value = ModelChecks.IsModelId(active) ? active : "";
        string echo = room.Read(self) ?? "";
        if ((published != null && published != value) ||
            (echo != value && (published == null || now >= retry)))
        {
            room.Publish(value);
            retry = now + 5;
        }
        published = value;
        foreach (var member in room.Members)
        {
            if (member == 0 || member == self) continue;
            string id = room.Read(member);
            if (ModelChecks.IsModelId(id)) choices[member] = id;
        }
        return true;
    }

    // Only trust the game's inventory-to-connection mapping, never a player name
    // or a connection number claimed by a lobby message.
    public void Map<T>(Dictionary<ulong, T> targets, string steamId, int inventoryConnection,
        int characterConnection, T target) where T : class
    {
        if (inventoryConnection != characterConnection ||
            !ulong.TryParse(steamId, NumberStyles.None, CultureInfo.InvariantCulture, out var member) ||
            !choices.ContainsKey(member)) return;
        if (!targets.TryAdd(member, target)) targets[member] = null;
    }

    public Entry Resolve(ulong member, Catalog catalog) =>
        choices.TryGetValue(member, out var id) ? catalog.Find(id) : null;
}
