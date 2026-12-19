// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;

internal static class SyncTests
{
    private sealed class Client(ulong user, Dictionary<ulong, string> data) : IRoom
    {
        public ulong Lobby { get; set; } = 10;
        public ulong Self => user;
        public IReadOnlyList<ulong> Members { get; set; } = [1, 2];
        public int Writes;
        public string Read(ulong member) => data.GetValueOrDefault(member);
        public void Publish(string model) { Writes++; data[user] = model; }
    }

    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        const string id = "studio.test";
        var data = new Dictionary<ulong, string>();
        var a = new Client(1, data);
        var b = new Client(2, data);
        var host = new RoomSync();
        var guest = new RoomSync();
        host.Poll(a, id, 0);
        guest.Poll(b, "", 0);
        check(guest.Resolve(1, catalog)?.ModelId == id, "guest sees host without wearing a model");
        check(guest.Resolve(1, new Catalog()) == null, "missing file remains original");
        guest.Poll(b, id, 1);
        host.Poll(a, id, 1);
        check(host.Resolve(2, catalog)?.ModelId == id && host.Resolve(1, catalog) == null, "guest visible, self excluded");
        var targets = new Dictionary<ulong, string>();
        host.Map(targets, "1", 0, 0, "self");
        host.Map(targets, "3", 1, 1, "outsider");
        host.Map(targets, "2", 1, 2, "stale connection");
        host.Map(targets, " 2", 1, 1, "invalid");
        check(targets.Count == 0, "ignore local, outsider, stale and malformed identities");
        host.Map(targets, "2", 1, 1, "remote");
        check(targets[2] == "remote", "map member to character");
        host.Map(targets, "2", 1, 1, "ambiguous");
        check(targets[2] == null, "ambiguous character excluded");
        check(a.Writes == 1 && b.Writes == 1, "no duplicate sends");
        guest.Poll(b, "", 2);
        host.Poll(a, id, 2);
        check(host.Resolve(2, catalog) == null && data[2] == "", "unequip propagates");
        foreach (string input in new[] { "../file.vrm", "https://example.com", "a." + new string('b', 95), "A.B", "a..b" })
        {
            data[2] = input;
            host.Poll(a, id, 3);
            check(host.Resolve(2, catalog) == null, "ignore invalid member data");
        }
        data[2] = id;
        host.Poll(a, id, 4);
        a.Members = [1];
        host.Poll(a, id, 5);
        check(host.Resolve(2, catalog) == null, "departed guest removed");
        a.Members = [2];
        check(!host.Poll(a, id, 6) && a.Writes == 1, "never write outside membership");
        a.Members = [1, 2];
        a.Lobby++;
        data.Clear();
        host.Poll(a, id, 7);
        check(a.Writes == 2 && host.Resolve(2, catalog) == null, "new lobby resets state");
        data.Clear();
        host.Poll(a, id, 8);
        check(a.Writes == 2, "delayed echo throttled");
        host.Poll(a, id, 12);
        check(a.Writes == 3, "dropped update retried");
        data.Clear();
        host.Poll(a, "", 13);
        check(a.Writes == 4 && data[1] == "", "unequip supersedes pending write");
        check(!guest.Poll(null, id, 14) && guest.Resolve(1, catalog) == null, "disconnect clears model");
    }
}
