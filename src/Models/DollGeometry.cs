// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Models;

internal static class DollGeometry
{
    // Evaluate in the imported bind pose. Hair, ears and eyes can be separate
    // meshes, or share a single skinned mesh with the rest of the outfit.
    internal static bool[][] Masks(Model model)
    {
        var head = new bool[model.Nodes.Length];
        for (int i = 0; i < head.Length; i++)
        {
            var node = model.Nodes[i];
            head[i] = node.BoneSlot == BoneSlot.Head || i > 0 && head[node.Parent];
        }
        return model.Groups.Select(g =>
        {
            if (g.Bones.Length == 0)
                return head[g.Node] ? Enumerable.Repeat(true, g.Vertices.Length / 3).ToArray() : null;
            if (!g.Bones.Any(b => head[b])) return null;
            var mask = new bool[g.Counts.Length];
            int next = 0;
            for (int i = 0; i < mask.Length; i++)
            {
                float weight = 0;
                for (int j = 0; j < g.Counts[i]; j++)
                {
                    var influence = g.Weights[next++];
                    if (head[g.Bones[influence.Index]]) weight += influence.Weight;
                }
                mask[i] = weight >= .5f;
            }
            return mask;
        }).ToArray();
    }

    internal static int[] Cut(bool[] mask, int[] triangles, Dictionary<int, int> vertices)
    {
        int Index(int i)
        {
            if (!vertices.TryGetValue(i, out int id)) vertices.Add(i, id = vertices.Count);
            return id;
        }
        var result = new List<int>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (!mask[a] || !mask[b] || !mask[c]) continue;
            result.Add(Index(a));
            result.Add(Index(b));
            result.Add(Index(c));
        }
        return result.ToArray();
    }
}
