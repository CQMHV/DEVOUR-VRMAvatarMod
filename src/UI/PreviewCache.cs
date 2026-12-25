// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.UI;

// Taking an entry transfers ownership. Active rigs can never be evicted.
internal sealed class PreviewCache<TKey, TValue>(int limit, int budget, Action<TValue> release) where TValue : class
{
    private readonly List<(TKey Key, TValue Value, int Size)> items = new();
    private int size;

    internal TValue Take(TKey key)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var item = items[i];
            if (!EqualityComparer<TKey>.Default.Equals(item.Key, key)) continue;
            size -= item.Size;
            items.RemoveAt(i);
            return item.Value;
        }
        return null;
    }

    internal void Put(TKey key, TValue value, int cost)
    {
        if (Take(key) is { } old) release(old);
        if (cost > budget) { release(value); return; }
        while (items.Count >= limit || size > budget - cost) Evict();
        items.Add((key, value, cost));
        size += cost;
    }

    private void Evict()
    {
        var item = items[0];
        items.RemoveAt(0);
        size -= item.Size;
        release(item.Value);
    }

    internal void Clear()
    {
        while (items.Count > 0) Evict();
    }
}

internal sealed class PreviewArchives
{
    private readonly PreviewCache<string, byte[]> data = new(8, 4 * 1024 * 1024, _ => { });

    internal Task<byte[]> Read(string directory, Cue[] track)
    {
        string key = string.Join("|", track.Select(c => $"{c.File}:{c.Id}:{c.Name}"));
        lock (data)
        {
            if (data.Take(key) is { } hit)
            {
                data.Put(key, hit, hit.Length);
                return Task.FromResult(hit);
            }
        }
        return Task.Run(() =>
        {
            var bytes = PreviewBundle.Build(directory, track);
            lock (data) data.Put(key, bytes, bytes.Length);
            return bytes;
        });
    }
}
