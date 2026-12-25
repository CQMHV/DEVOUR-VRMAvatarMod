// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Text;
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.UI;

internal static class PreviewBundleTests
{
    public static void Run(string temp, Action<bool, string> check, Action<Action, string> reject)
    {
        var first = Ending.All[0].Players[0].Clips[0];
        reject(() => PreviewBundle.Build(temp, []), "empty track");
        reject(() => PreviewBundle.Build(temp, [first with { File = 8 }]), "invalid file number");
        File.WriteAllBytes(Path.Combine(temp, "sharedassets1.assets"), new byte[64]);
        reject(() => PreviewBundle.Build(temp, [first]), "unknown asset format");

        string root = Environment.GetEnvironmentVariable("DEVOUR_PREVIEW_DATA");
        if (string.IsNullOrEmpty(root)) return;
        var archives = new PreviewArchives();
        var bytes = archives.Read(root, [first]).GetAwaiter().GetResult();
        check(ReferenceEquals(bytes, archives.Read(root, [first with { Start = 2 }]).GetAwaiter().GetResult()),
            "different timing reuses identical serialized animation");
        reject(() => archives.Read(root, [first with { Name = "wrong" }]).GetAwaiter().GetResult(),
            "a cached archive must not bypass clip name checks");
        reject(() => PreviewBundle.Build(root, [first with { Name = "wrong" }]), "renamed clip");
        reject(() => PreviewBundle.Build(root, [first with { Id = int.MaxValue }]), "missing clip");
        reject(() => PreviewBundle.Build(root, [first with { Id = 1 }]), "non-animation asset");
        void Event(int id, string clip, string name, float expected, bool indirect = true)
        {
            var data = PreviewBundle.Build(root, [new(-1, id, clip, 0, 1, 0, 1)]);
            int start = data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(name));
            int offset = start - (indirect ? 24 : 8);
            check(offset >= 0 && (!indirect || Encoding.ASCII.GetString(data, start - 16, 12) == "ExecuteEvent") &&
                Math.Abs(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset)) - expected) < .000001f,
                $"preview event {clip} {name}");
        }
        foreach (var (map, id) in new[] { (Target.Anna, 1659), (Target.Molly, 1619), (Target.Sam, 1950),
            (Target.Nathan, 1838), (Target.Kai, 1604) })
        {
            var pickup = Interaction.All.Single(a => a.Map == map && a.Contact > 0);
            Event(id, pickup.Monster, "OnKnockoutGrabRagdoll", pickup.Contact);
        }
        Event(1950, "KillSequence", "OnKnockoutBreakNeck", Interaction.NeckBreak);
        Event(1951, "KillSequence", "OnKnockoutDropPlayer", Interaction.Drop);
        Event(1604, "KnockoutConfetti2", "OnKaiKnockoutFirstHit", Interaction.FirstHit, false);
        Event(1604, "KnockoutConfetti2", "OnKaiKnockoutHit", Interaction.SecondHit, false);
        Event(1604, "KnockoutConfetti2", "OnKaiKnockoutShowBat", Interaction.ShowBat, false);
        Event(1604, "KnockoutConfetti2", "OnKaiKnockoutHideBat", Interaction.HideBat, false);
        var tracks = Ending.All.SelectMany(e => e.Players.Select(p => p.Clips).Append(e.Monster))
            .Where(t => t.Length > 0).ToArray();
        foreach (var cues in tracks)
        {
            var archive = PreviewBundle.Build(root, cues);
            var expected = cues.DistinctBy(c => (c.File, c.Id)).ToArray();
            check(expected.DistinctBy(c => c.Name).Count() == expected.Length, "unambiguous track names");
            Verify(archive, expected, check);
        }
        Console.WriteLine($"Ending assets verified: {tracks.Length} tracks, " +
            $"{tracks.SelectMany(x => x).DistinctBy(c => (c.File, c.Id)).Count()} unique clips");
    }

    private static void Verify(byte[] data, Cue[] clips, Action<bool, string> check)
    {
        int Big(int offset) => BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset));
        long Long(int offset) => BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(offset));
        int Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
        string Text(int offset) => Encoding.UTF8.GetString(data, offset + 4, Int(offset));
        check(Encoding.ASCII.GetString(data, 0, 8) == "UnityFS\0" && Big(8) == 8 &&
            Long(30) == data.Length && Big(38) == Big(42) && Big(46) == 0x240, "archive header");
        int file = (64 + Big(38) + 15) & ~15;
        check(Big(80) == 1 && Big(84) == data.Length - file && Big(88) == Big(84) &&
            Big(94) == 1 && Long(98) == 0 && Long(106) == Big(84) && Big(114) == 4, "block and node");
        int start = file + (int)Long(file + 32);
        check(Big(file + 8) == 22 && Long(file + 24) == data.Length - file &&
            file + 48 + Big(file + 20) <= start && Int(file + 65) == 2 &&
            Int(file + 69) == 142 && Int(file + 92) == 74, "serialized file header");
        check(Int(file + 115) == clips.Length + 1 && Int(start + 36) == clips.Length &&
            Int(start + 40 + clips.Length * 12) == clips.Length, "object index and preload table");
        int entry = start + 44 + clips.Length * 12;
        for (int i = 0; i < clips.Length; i++)
        {
            int row = file + 120 + 24 * (i + 1);
            int obj = start + (int)BitConverter.ToInt64(data, row + 8);
            check(Int(row) == i + 2 && Int(row + 20) == 1 && obj + Int(row + 16) <= data.Length &&
                Text(obj) == clips[i].Name, "clip object and range");
            check(Text(entry) == $"assets/preview/{i:D2}.anim", "container path");
            entry = (entry + 4 + Int(entry) + 3) & ~3;
            check(Int(entry) == i && Int(entry + 4) == 1 && Int(entry + 8) == 0 &&
                Int(entry + 12) == i + 2 && Int(start + 44 + 12 * i) == i + 2, "container references");
            entry += 20;
        }
        check(entry + 80 == start + Int(file + 120 + 16), "container size");
    }
}
