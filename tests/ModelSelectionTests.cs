// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.UI;

internal static class ModelSelectionTests
{
    public static void Run(Catalog catalog, Action<bool, string> check)
    {
        foreach (var slot in Enum.GetValues<Target>())
        {
            var stock = new ModelSelection(catalog, slot, "");
            check(stock.AllowsStockIdle("") == (slot != Target.Player), $"original idle scope {slot}");
            if (stock.Individual)
            {
                check(!stock.AllowsStockIdle("missing"), $"inherited missing VRM stays missing for {slot}");
                stock.Stock();
                check(stock.AllowsStockIdle("custom"), $"explicit original overrides custom for {slot}");
            }
            stock.Choose(catalog.Models[0]);
            check(!stock.AllowsStockIdle(""), $"VRM never reveals original for {slot}");
            var pose = new PoseChoice(slot);
            check(pose.Selected == null, $"standing before explicit opt-in for {slot}");
            var expected = slot switch
            {
                Target.Boss => 7, Target.Demon => 4, _ => 1
            };
            var options = IdleProfile.Choices(slot);
            check(options.Length == expected && options.Select(o => o.Slot).Distinct().Count() == expected,
                $"unique idle targets for {slot}");
            foreach (var profile in options)
            {
                pose.Step(1);
                check(pose.Selected == profile && (profile.Slot == slot ||
                    MonsterOutfits.Category(profile.Slot) == slot), $"category scope {slot} {profile.Slot}");
            }
            pose.Step(1);
            check(pose.Selected == options[0], "wrap forward");
            pose.Step(-1);
            check(pose.Selected == options[^1], "wrap backward");
            pose.Stand();
            check(pose.Selected == null, "return to standing");
        }
        check(IdleProfile.Choices(Target.Zara).Single().Controller == "AzazelZaraHuman" &&
            IdleProfile.Choices(Target.Doll).Single().Clip == "CreepyDollIdle" &&
            IdleProfile.Choices(Target.Player).Single().Controller == "PlayerControllerNew", "role-specific sources");
        check(IdleProfile.IncludePart(Target.Zara, "Hair-Transparent", "Human Form") &&
            !IdleProfile.IncludePart(Target.Zara, "Hair-Transparent", "Spider Form"), "only human Zara hair");
        check(IdleProfile.IncludePart(Target.Doll, "Head", "SurvivalDoll") &&
            IdleProfile.IncludePart(Target.Doll, "LeftEye_Low", "Eyes") &&
            !IdleProfile.IncludePart(Target.Doll, "Head_LOD1", "SurvivalDoll"), "original offering head and eyes");
        check(IdleProfile.IncludePart(Target.Inmate, "LOD0", "Wheel") &&
            !IdleProfile.IncludePart(Target.Inmate, "LOD2", "Wheel"), "wheelchair highest detail only");
        var empty = new Catalog();
        var draft = new ModelSelection(empty, Target.Doll, "");
        check(draft.Following && draft.Effective("toy") == "toy" && draft.Card(0) == null, "empty inherited");
        draft.Stock();
        check(draft.Choice == MonsterOutfits.Original && draft.Effective("toy") == "" &&
            draft.CanApply(empty, "", false, false), "stock even with no files");
        draft.Follow();
        check(!draft.CanApply(empty, "", false, false), "no change");
        var player = new ModelSelection(catalog, Target.Player, "");
        var item = catalog.Models[0];
        player.Choose(item);
        check(!player.Following && player.Choice == item.ModelId && player.CanApply(catalog, "", false, true),
            "choose by ID");
        check(!player.CanApply(catalog, "", false, false) && !player.CanApply(catalog, "", true, true) &&
            !player.CanApply(empty, "", false, true) && !player.CanApply(catalog, "other", false, true),
            "block pending, failed, stale catalog or changed selection");
        check(new ModelSelection(catalog, Target.Player, "").Original, "leaving discards draft");
        var missing = new ModelSelection(catalog, Target.Corpse, "missing");
        check(missing.Effective("x") == "missing" && !missing.CanApply(catalog, "missing", false, true),
            "missing is never silently cleared");
        missing.Follow();
        check(missing.CanApply(catalog, "missing", false, false) && missing.Effective("x") == "x",
            "inherit even if category file missing");
        var many = new Catalog();
        for (int i = 0; i < 7; i++) many.Models.Add(item);
        var pages = new ModelSelection(many, Target.Boss, "");
        pages.Move(2);
        check(pages.Pages == 2 && pages.Page == 1 && pages.Card(0) == item && pages.Card(1) == null,
            "last page and blank cells");
        pages.Move(-3);
        check(pages.Page == 0 && pages.Card(-1) == null && pages.Card(6) == null, "bounded page");
    }
}
