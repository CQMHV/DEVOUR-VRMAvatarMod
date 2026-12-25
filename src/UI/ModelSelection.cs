// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;

namespace Devour.VRMAvatarMod.UI;

// A draft belongs to one slot and one catalog snapshot. Only Apply commits it.
internal sealed class ModelSelection(Catalog catalog, Target target, string current)
{
    internal const int PageSize = 6;
    private readonly string saved = current;
    public Target Slot => target;
    public bool Individual => MonsterOutfits.Individual(target);
    public string Choice { get; private set; } = current;
    public bool Following => Individual && Choice == "";
    public bool Original => Choice == (Individual ? MonsterOutfits.Original : "");
    public int Pages => Math.Max(1, (catalog.Models.Count + PageSize - 1) / PageSize);
    public int Page { get; private set; } = Math.Max(0, catalog.Models.FindIndex(x => x.ModelId == current)) / PageSize;
    public void Move(int step) => Page = Math.Clamp(Page + step, 0, Pages - 1);
    public Entry Card(int i)
    {
        int index = Page * PageSize + i;
        return (uint)i < PageSize && index < catalog.Models.Count ? catalog.Models[index] : null;
    }

    public string Effective(string category) => Following ? category : Original ? "" : Choice;
    public bool UsesStock(string category) => Effective(category).Length == 0;
    public IdleProfile? PreviewPose(IdleProfile? pose) => pose ??
        (target == Target.Player && Original ? IdleProfile.StandingPlayer : null);

    public void Choose(Entry entry)
    {
        if (entry != null && catalog.Find(entry.ModelId) == entry) Choice = entry.ModelId;
    }
    public void Stock() => Choice = Individual ? MonsterOutfits.Original : "";
    public void Follow() { if (Individual) Choice = ""; }
    public bool Matches(Catalog models, string id) => catalog == models && saved == id;
    public bool CanApply(Catalog models, string id, bool busy, bool ready) =>
        !busy && Matches(models, id) && Choice != saved &&
        (Following || Original || ready && catalog.Has(Choice));
}
