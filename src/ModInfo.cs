// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod;

internal static partial class ModInfo
{
    public const string Id = "devour.vrmavatarmod";
    public const string Title = "DEVOUR-VRMAvatarMod";
    public static string ModelDirectory(string root) => Path.Combine(root, Title, "Models");
}
