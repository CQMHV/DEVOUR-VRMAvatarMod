// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;

namespace Devour.VRMAvatarMod.UI;

internal enum Target { Player, Boss, Demon }

internal sealed class MatchSelection
{
    public Target Target { get; private set; }
    public int Index { get; private set; }
    public Entry Selected => Index == 0 ? null : catalog.Models[Index - 1];
    private Catalog catalog;
    private string current;

    public void Reset(Target target, Catalog models, string id)
    {
        Target = target;
        catalog = models;
        current = id;
        Index = models.Models.FindIndex(item => item.ModelId == id) + 1;
    }

    public void Step(int direction)
    {
        int count = catalog.Models.Count + 1;
        Index = (Index + direction + count) % count;
    }

    public bool Matches(Catalog models, string id) => catalog == models && current == id;

    public bool CanApply(Catalog models, string id, bool busy) =>
        !busy && Matches(models, id) && (Selected?.ModelId ?? "") != id;
}
