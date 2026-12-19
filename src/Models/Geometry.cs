// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Models;

internal static class Geometry
{
    public static int[] Indices(Section section, bool doubleSided)
    {
        var source = section.Triangles;
        if (!doubleSided) return source;
        int n = source.Length;
        var output = new int[checked(n * 2)];
        source.CopyTo(output, 0);
        for (int i = 0; i < n; i += 3)
        {
            output[n + i] = source[i];
            output[n + i + 1] = source[i + 2];
            output[n + i + 2] = source[i + 1];
        }
        return output;
    }
}
