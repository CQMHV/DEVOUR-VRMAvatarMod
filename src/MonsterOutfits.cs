// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod;

// Explicit values are also the slot numbers on the wire.
internal enum Target : byte
{
    Player = 0, Boss = 1, Demon = 2,
    Anna = 3, Molly = 4, Zara = 5, Sam = 6, Nathan = 7, April = 8, Kai = 9,
    Cultist = 10, Inmate = 11, Ghost = 12, Corpse = 13, Offering = 14, Doll = 15
}

internal readonly record struct MonsterOutfits(string Boss, string Demon,
    IReadOnlyDictionary<Target, string> Overrides = null, string Offering = "")
{
    public const string Original = "@original";
    public static readonly Target[] Individuals = Enum.GetValues<Target>().Where(Individual).ToArray();
    public static bool Individual(Target slot) => slot > Target.Demon && slot != Target.Offering;
    public static Target Category(Target slot) => slot is Target.Offering or Target.Doll ? Target.Offering :
        IsBoss(slot) ? Target.Boss : Target.Demon;
    public static bool IsBoss(Target slot) => slot == Target.Boss || slot is >= Target.Anna and <= Target.Kai;

    // Include the category default for as-yet unknown humanoid variants.
    internal bool Uses(Target category)
    {
        if (!string.IsNullOrEmpty(Resolve(category))) return true;
        foreach (var slot in Individuals)
            if (Category(slot) == category && !string.IsNullOrEmpty(Resolve(slot))) return true;
        return false;
    }

    public MonsterOutfits ForScene(IReadOnlyCollection<Target> slots)
    {
        if (slots.Count == 0) return default;
        return new(slots.Any(IsBoss) ? Boss : "", slots.Any(t => Category(t) == Target.Demon) ? Demon : "",
            Overrides?.Where(p => slots.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value),
            slots.Any(t => Category(t) == Target.Offering) ? Offering : "");
    }

    public string Resolve(Target slot)
    {
        if (Overrides != null && Overrides.TryGetValue(slot, out var id) && !string.IsNullOrEmpty(id))
            return id == Original ? "" : id;
        return Category(slot) switch { Target.Offering => Offering, Target.Boss => Boss, _ => Demon };
    }
}

internal sealed class MonsterPolicy
{
    private nint connection;
    private bool played;
    public bool Guest => connection != 0;
    public bool Personal { get; private set; }

    public void Observe(nint server, bool inMatch, bool lobby)
    {
        if (server != connection || (played && lobby))
        {
            connection = server;
            Personal = false;
            played = false;
        }
        if (inMatch && !lobby) played = true;
    }

    public void Toggle()
    {
        if (Guest) Personal = !Personal;
    }

    public MonsterOutfits Choose(MonsterOutfits mine, MonsterOutfits host) =>
        Guest && !Personal ? host : mine;
}
