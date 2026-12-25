// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Text;

namespace Devour.VRMAvatarMod.UI;

// DEVOUR Windows player, serialized file v22, no type trees. Extract only the
// requested AnimationClips. Never load a map, director, script or game object.
internal static class PreviewBundle
{
    private const string Version = "2022.3.62f2";
    private static readonly byte[] ClipType = Convert.FromHexString("4A00000000FFFFB4377C9ECDEC903D985CE3C669308FAA");
    private static readonly byte[] BundleType = Convert.FromHexString("8E00000000FFFF97DA5F4688E45A57C8B42D4F42497297");

    internal static byte[] Build(string directory, Cue[] cues)
    {
        if (cues.Length is < 1 or > 64) throw new InvalidDataException("Invalid preview track");
        var sources = cues.DistinctBy(c => (c.File, c.Id)).ToArray();
        var clips = new Dictionary<(int, int), byte[]>();
        foreach (var group in sources.GroupBy(c => c.File))
        {
            if (group.Key is < -1 or > 7) throw new InvalidDataException("Invalid animation file");
            string file = group.Key == -1 ? "resources.assets" : $"sharedassets{group.Key}.assets";
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(directory, file)));
            ReadClips(reader, group.ToDictionary(c => (long)c.Id), clips);
        }
        if (cues.Any(c => !clips.TryGetValue((c.File, c.Id), out var bytes) ||
            !NameMatches(bytes, c.Name))) throw new InvalidDataException("Preview track does not match installed game");
        var name = Guid.NewGuid().ToString("N");
        byte[][] objects = [Container(name, sources.Length), .. sources.Select(c => clips[(c.File, c.Id)])];
        return Archive(name, Serialized(objects));
    }

    private static bool NameMatches(byte[] bytes, string name)
    {
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        return length > 0 && length <= bytes.Length - 4 && Encoding.UTF8.GetString(bytes, 4, length) == name;
    }

    private static void ReadClips(BinaryReader r, Dictionary<long, Cue> wanted, Dictionary<(int, int), byte[]> clips)
    {
        var stream = r.BaseStream;
        var header = r.ReadBytes(48);
        if (header.Length != 48 || BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(8)) != 22 ||
            header[16] != 0 || BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(24)) != stream.Length ||
            Encoding.ASCII.GetString(r.ReadBytes(Version.Length + 1)) != Version + "\0" ||
            r.ReadInt32() != 19 || r.ReadBoolean())
            throw new InvalidDataException("Unsupported DEVOUR asset format");
        long data = BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(32));
        int count = r.ReadInt32();
        if (count is < 1 or > 65536 || data < 48 || data > stream.Length)
            throw new InvalidDataException("Invalid preview asset header");
        int clipType = -1;
        for (int i = 0; i < count; i++)
        {
            var type = r.ReadBytes(23);
            if (type.AsSpan().SequenceEqual(ClipType)) clipType = i;
            if (BinaryPrimitives.ReadInt32LittleEndian(type) == 114) stream.Position += 16;
        }
        int objects = r.ReadInt32();
        stream.Position = (stream.Position + 3) & ~3L;
        if (clipType < 0 || objects is < 1 or > 1000000 || stream.Position + objects * 24L > data)
            throw new InvalidDataException("Invalid preview asset index");
        for (int i = 0; i < objects && wanted.Count > 0; i++)
        {
            long id = r.ReadInt64();
            long offset = r.ReadInt64();
            int size = r.ReadInt32();
            int type = r.ReadInt32();
            if (!wanted.Remove(id, out var cue)) continue;
            if (type != clipType || size is < 4 or > 4194304 || offset < 0 || offset > stream.Length - data - size)
                throw new InvalidDataException("Invalid animation object " + cue.Name);
            long next = stream.Position;
            stream.Position = data + offset;
            var bytes = r.ReadBytes(size);
            if (bytes.Length != size) throw new EndOfStreamException();
            clips.Add((cue.File, cue.Id), bytes);
            stream.Position = next;
        }
    }

    private static void Align(BinaryWriter w, int alignment)
    {
        while (w.BaseStream.Position % alignment != 0) w.Write((byte)0);
    }

    private static byte[] Container(string name, int count)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        void Text(string text)
        {
            w.Write(text.Length);
            w.Write(Encoding.ASCII.GetBytes(text));
            Align(w, 4);
        }
        void Pointer(int index) { w.Write(0); w.Write(2L + index); }
        Text(name);
        w.Write(count);
        for (int i = 0; i < count; i++) Pointer(i);
        w.Write(count);
        for (int i = 0; i < count; i++)
        {
            Text($"assets/preview/{i:D2}.anim");
            w.Write(i);
            w.Write(1);
            Pointer(i);
        }
        w.Write(new byte[20]); // No main asset.
        w.Write(1);
        Text(name);
        w.Write(0); // No dependencies.
        w.Write(0); // Not a streamed scene.
        w.Write(1);
        w.Write(0);
        w.Write(0);
        return buffer.ToArray();
    }

    private static byte[] Serialized(byte[][] objects)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        w.Write(new byte[48]);
        w.Write(Encoding.ASCII.GetBytes(Version + "\0"));
        w.Write(19);
        w.Write(false);
        w.Write(2);
        w.Write(BundleType);
        w.Write(ClipType);
        w.Write(objects.Length);
        Align(w, 4);
        long offset = 0;
        for (int i = 0; i < objects.Length; i++)
        {
            w.Write(i + 1L);
            w.Write(offset);
            w.Write(objects[i].Length);
            w.Write(i == 0 ? 0 : 1);
            offset += (objects[i].Length + 7) & ~7;
        }
        w.Write(new byte[13]); // Empty scripts, externals, reference types and user info.
        int metadata = (int)buffer.Position - 48;
        Align(w, 16);
        long data = buffer.Position;
        foreach (var bytes in objects)
        {
            Align(w, 8);
            w.Write(bytes);
        }
        buffer.Position = 8;
        w.Write(BinaryPrimitives.ReverseEndianness(22));
        buffer.Position = 20;
        w.Write(BinaryPrimitives.ReverseEndianness(metadata));
        w.Write(BinaryPrimitives.ReverseEndianness(buffer.Length));
        w.Write(BinaryPrimitives.ReverseEndianness(data));
        return buffer.ToArray();
    }

    // One uncompressed UnityFS block. The archive lives only until Unity loads it.
    private static byte[] Archive(string name, byte[] file)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        void Big(int value) => w.Write(BinaryPrimitives.ReverseEndianness(value));
        void Long(long value) => w.Write(BinaryPrimitives.ReverseEndianness(value));
        var path = Encoding.ASCII.GetBytes("CAB-" + name + "\0");
        int info = 16 + 4 + 10 + 4 + 20 + path.Length;
        w.Write(Encoding.ASCII.GetBytes("UnityFS\0"));
        Big(8);
        w.Write(Encoding.ASCII.GetBytes("5.x.x\0" + Version + "\0"));
        long sizeAt = buffer.Position;
        Long(0);
        Big(info);
        Big(info);
        Big(0x240); // Combined block/directory info, aligned block data.
        Align(w, 16);
        w.Write(new byte[16]);
        Big(1);
        Big(file.Length);
        Big(file.Length);
        w.Write((short)0);
        Big(1);
        Long(0);
        Long(file.Length);
        Big(4);
        w.Write(path);
        Align(w, 16);
        w.Write(file);
        buffer.Position = sizeAt;
        Long(buffer.Length);
        return buffer.ToArray();
    }
}
