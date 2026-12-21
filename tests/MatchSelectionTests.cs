// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.UI;

internal static class MatchSelectionTests
{
    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        var choice = new MatchSelection();
        var empty = new Catalog();
        choice.Reset(Target.Player, empty, "");
        choice.Step(-1);
        check(choice.Selected == null && !choice.CanApply(empty, "", false), "empty wardrobe keeps stock");
        var item = catalog.Models.Single();
        choice.Reset(Target.Player, catalog, "");
        choice.Step(1);
        check(choice.Selected == item && choice.CanApply(catalog, "", false), "equip first VRM from stock");
        check(!choice.CanApply(catalog, "", true), "no concurrent loads");
        check(!choice.CanApply(empty, "", false), "refresh invalidates pending choice");
        check(!choice.CanApply(catalog, item.ModelId, false), "external change invalidates choice");
        choice.Reset(Target.Player, catalog, "");
        check(choice.Index == 0 && choice.Selected == null, "reopening discards browsing");
        choice.Step(-1);
        check(choice.Selected == item, "previous from stock wraps to last model");
        choice.Step(1);
        check(choice.Index == 0, "next from last model wraps to stock");
        foreach (var target in new[] { Target.Player, Target.Boss, Target.Demon })
        {
            choice.Reset(target, catalog, item.ModelId);
            check(choice.Target == target && choice.Selected == item &&
                !choice.CanApply(catalog, item.ModelId, false), "active selection for " + target);
            choice.Step(-1);
            check(choice.Selected == null && choice.CanApply(catalog, item.ModelId, false), "restore " + target);
        }
        choice.Reset(Target.Boss, catalog, "missing");
        check(choice.Index == 0 && choice.CanApply(catalog, "missing", false), "clear missing monster");
    }
}
