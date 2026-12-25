// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.UI;

internal readonly record struct Cue(int File, int Id, string Name, float Start, float Duration, float Offset, float Speed)
{
    public static int IndexAt(Cue[] cues, float time)
    {
        for (int i = cues.Length - 1; i > 0; i--)
            if (time >= cues[i].Start) return i;
        return 0;
    }

    internal static float SampleTime(float time, float duration, bool loop)
    {
        // A still pose such as DieFwdEnd has a timeline duration but no elapsed clip time.
        if (duration == 0 || time <= 0) return 0;
        return loop ? time % duration : Math.Min(time, MathF.BitDecrement(duration));
    }

    // Adjacent clips overlap during Timeline crossfades. Recompute from absolute
    // time so dragging backwards never depends on the previously sampled frame.
    internal static (int Index, float Weight) BlendAt(Cue[] cues, float time)
    {
        int index = IndexAt(cues, time);
        if (index == 0) return (0, 1);
        float overlap = cues[index - 1].End - cues[index].Start;
        if (overlap <= 0) return (index, 1);
        float t = Math.Clamp((time - cues[index].Start) / overlap, 0, 1);
        return (index, t * t * (3 - 2 * t));
    }

    public float End => Start + Duration;
    public float TimeAt(float time) => Offset + Math.Clamp(time - Start, 0, Duration) * Speed;
}

// Cache by absolute frame. A seek into the past must not move the simulator
// or run one-shot events a second time.
internal sealed class EndingFrames<T>
{
    private readonly List<T> samples = new();
    internal int Count => samples.Count;
    internal T At(float elapsed, Func<int, T> capture)
    {
        int frame = Interaction.FallFrame(elapsed);
        while (samples.Count <= frame) samples.Add(capture(samples.Count));
        return samples[frame];
    }
}

internal readonly record struct Placement(float X, float Y, float Z, float Qx, float Qy, float Qz, float Qw);
internal sealed record PlayerTrack(Cue[] Clips, Placement Partner = default);
internal sealed record Ending(Target Map, int Number, string Director, float CameraEnd, PlayerTrack[] Players, Cue[] Monster)
{
    internal int BuildIndex => Array.IndexOf(PreviewSequence.Maps, Map) + 1;

    internal float? RagdollTime => (Map, Number) switch
    {
        (Target.Sam, 3) => Players.Max(p => p.Clips[0].Start),
        (Target.April, 2) => Players.Min(p => p.Clips[0].End),
        _ => null
    };

    internal bool ManorStrike => (Map, Number) == (Target.April, 0);
    internal static float VeilLift(float initial, float elapsed) =>
        initial + (3f - initial) * Math.Clamp(elapsed / .5f, 0f, 1f);

    internal bool HasPhysics => ManorStrike || RagdollTime.HasValue || (Map, Number) is (Target.Kai, 1) or (Target.Sam, 1);

    internal bool CanScreen(int active, bool running, bool solo, bool loaded) =>
        BuildIndex > 0 && (active == 0 ? !running && !loaded : active == BuildIndex && running && solo);

    internal static bool IsSpawnMarker(string name) =>
        name.Split(' ', 2)[0].EndsWith("SpawnPoint", StringComparison.Ordinal);

    internal bool HasCrawl => (Map, Number) is (Target.Anna, 3) or (Target.Zara, 1);
    internal bool NeedsNavigation => HasCrawl || (Map, Number) is
        (Target.Anna, 2) or (Target.Molly, 3) or (Target.Zara, 0) or (Target.Nathan, 1);

    internal string ArrivalSignal(int index) => (Map, Number) switch
    {
        (Target.Anna, 3) => "DemonsCrawlToPlayers",
        (Target.Zara, 1) => "SpidersCrawlToPlayers",
        (Target.Anna, 2) => "WalkToCage",
        (Target.Molly, 3) => "EnableBehaviorTree",
        (Target.Zara, 0) => index == 0 ? "FirstSpiderAttackZara" : "SpidersAttackZara",
        (Target.Nathan, 1) => null,
        _ => throw new InvalidOperationException(Director)
    };

    internal int ArrivalCount(int actors, int players) =>
        (Map, Number) == (Target.Nathan, 1) ? Math.Min(actors, PlayerCount(players)) : actors;

    internal int PlayerCount(int requested) => Math.Clamp(requested, 1, Players.Length);
    internal int NextCount(int current) => PlayerCount(current) % Players.Length + 1;
    internal bool Includes(int index, int count) => index >= 0 && index < PlayerCount(count);

    internal int TrackSeat(string name)
    {
        for (int i = 0; i < Players.Length; i++)
            if (name == $"Player {i + 1}" || name == $"Player Track {i + 1}") return i;
        return -1;
    }

    internal bool MatchesSeat(string name, int seat)
    {
        if (seat < 0 || seat >= Players.Length) return false;
        if (Players.Length == 1 && name == "Player Position") return true;
        string prefix = $"Player {seat + 1}";
        return name == prefix + " Position" || name == prefix + " Altar Position" ||
            name == prefix + " Crawl Position" || name == prefix + " Dead Position";
    }

    // Keep a common playhead even for still poses and seats that enter late.
    internal float Duration { get; } = Math.Max(CameraEnd,
        Players.SelectMany(p => p.Clips).Concat(Monster).Max(c => c.End));

    // Director bindings, clip references, clip-in, speed and local anchor transforms.
    // Number zero denotes the victory. The other three are in the game's asset order.
    public static readonly Ending[] All =
    [
        new(Target.Anna, 1, "Fail Ending 1", 22.28245f,
            [new([new(1, 2006, "DieFwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-0.67103f, -0.50098f, 0.10841f, -0.04849f, -0.37076f, -0.02008f, -0.92725f)),
             new([new(1, 2006, "DieFwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-0.57573f, -1.06067f, 1.27055f, -0.01076f, -0.85297f, -0.23884f, -0.46399f)),
             new([new(1, 2005, "DieBwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-0.89752f, -0.76979f, -0.11175f, -0.1103f, -0.88438f, -0.0498f, -0.45081f)),
             new([new(1, 2005, "DieBwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(1.20732f, 0.68454f, -0.55855f, -0.6707f, 0.0003f, 0.73621f, 0.09035f))],
            [new(-1, 1598, "Zombie Scratch Idle", 0.0f, 5.4f, 0.0f, 1.0f), new(1, 1996, "Laughing", 4.11951f, 9.76667f, 0.0f, 1.0f)]),
        new(Target.Anna, 2, "Fail Ending 2", 22.28245f,
            [new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)]),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)]),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)]),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)])],
            []),
        new(Target.Anna, 3, "Fail Ending 3", 22.26667f,
            [new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(0.804f, 2.803f, 2.953f, 0.0017f, -0.99879f, -0.00299f, -0.04903f)),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(0.51966f, 2.8023f, 2.99014f, 0.00169f, -0.99779f, -0.00299f, 0.06641f)),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(-0.87439f, 2.7965f, 4.27763f, 0.00163f, -0.96194f, -0.00288f, -0.27324f)),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(0.27639f, 2.79799f, 4.4283f, 0.0017f, -0.99997f, -0.00299f, -0.00633f))],
            [new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.13333f, 0.0f, 1.0f)]),
        new(Target.Anna, 0, "Win Ending", 58.2427f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.61667f, 6.13333f, 0.0f, 1.0f)], new(-0.91879f, -0.01943f, -2.77792f, 0.0f, -0.09737f, 0.0f, -0.99525f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.61667f, 6.13333f, 0.0f, 1.0f)], new(3.90693f, -0.01943f, 0.64688f, 0.0f, 0.67842f, 0.0f, -0.73468f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.61667f, 6.13333f, 0.0f, 1.0f)], new(0.80303f, -0.01943f, 5.07356f, 0.0f, 0.99691f, 0.0f, -0.07861f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.61667f, 6.13333f, 0.0f, 1.0f)], new(-4.105f, -0.01943f, 1.52891f, 0.0f, 0.73649f, 0.0f, 0.67645f))],
            [new(-1, 1602, "Bent", 2.48333f, 6.26667f, 0.0f, 1.0f), new(1, 2009, "Zombie_OnFire_1", 7.61667f, 8.96667f, 0.0f, 1.0f), new(-1, 1760, "Idle1", 15.61667f, 6.2f, 0.0f, 1.0f), new(1, 1996, "Laughing", 20.55f, 9.76667f, 0.0f, 1.0f), new(-1, 1760, "Idle1", 29.28333f, 4.95833f, 0.0f, 1.0f)]),
        new(Target.Molly, 1, "Asylum Altar Fail Ending", 26.28245f,
            [new([new(2, 1421, "BeingDragged", 13.0f, 2.26667f, 3.0f, 1.0f)], new(-2.935f, -0.115f, -5.811f, 0.0f, 0.18901f, 0.0f, 0.98198f)),
             new([new(2, 1421, "BeingDragged", 13.0f, 2.26667f, 3.0f, 1.0f)], new(-1.473f, -0.115f, -5.861f, 0.0f, 0.18901f, 0.0f, 0.98198f)),
             new([new(2, 1421, "BeingDragged", 13.0f, 2.26667f, 3.0f, 1.0f)], new(-3.988f, -0.115f, -5.068f, 0.0f, 0.18901f, 0.0f, 0.98198f)),
             new([new(2, 1421, "BeingDragged", 13.0f, 2.26667f, 3.0f, 1.0f)], new(-0.459f, -0.115f, -5.135f, 0.0f, 0.18901f, 0.0f, 0.98198f))],
            [new(2, 1412, "Idle1Movement", 0.0f, 0.83333f, 0.0f, 1.0f)]),
        new(Target.Molly, 2, "Asylum Canteen Fail Ending", 22.28245f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.0f, 0.0f, 1.0f), new(-1, 1601, "Laying Seizure", 6.0f, 5.0f, 0.0f, 1.0f)], new(0.6293f, -0.05084f, 0.62353f, -0.00904f, 0.89914f, 0.01861f, -0.43718f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.0f, 0.0f, 1.0f), new(-1, 1601, "Laying Seizure", 6.0f, 5.0f, 0.0f, 1.0f)], new(-0.51676f, 0.00498f, -0.26524f, 0.01853f, 0.44468f, 0.0092f, 0.89545f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.0f, 0.0f, 1.0f), new(-1, 1601, "Laying Seizure", 6.0f, 5.0f, 0.0f, 1.0f)], new(0.63087f, 0.02526f, -0.56186f, -0.01833f, 0.46331f, 0.00959f, -0.88596f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.0f, 0.0f, 1.0f), new(-1, 1601, "Laying Seizure", 6.0f, 5.0f, 0.0f, 1.0f)], new(-0.46311f, 0.00282f, 0.46712f, 0.01719f, 0.94087f, 0.01152f, 0.33815f))],
            [new(2, 1442, "Cultist Run", 0.0f, 2.83333f, 0.0f, 0.2f)]),
        new(Target.Molly, 3, "Asylum Morgue Fail Ending", 26.28245f,
            [new([new(2, 1428, "Laying Sleeping", 0.0f, 1.7f, 0.0f, 1.0f)]),
             new([new(2, 1428, "Laying Sleeping", 0.0f, 1.7f, 0.0f, 1.0f)]),
             new([new(2, 1428, "Laying Sleeping", 0.0f, 1.7f, 0.0f, 1.0f)]),
             new([new(2, 1428, "Laying Sleeping", 0.0f, 1.7f, 0.0f, 1.0f)])],
            []),
        new(Target.Molly, 0, "Asylum Win Ending", 66.37339f,
            [new([new(0, 1492, "MOB1_Walk_F_Loop", 45.46667f, 5.73333f, 0.0f, 0.5f), new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 50.73333f, 6.13333f, 0.0f, 1.0f)], new(0.03007f, -0.38812f, 6.24125f, 0.0f, -0.12448f, 0.0f, -0.99222f)),
             new([new(0, 1492, "MOB1_Walk_F_Loop", 45.46667f, 5.73333f, 0.0f, 0.5f), new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 50.73333f, 6.13333f, 0.0f, 1.0f)], new(-0.32937f, -0.38812f, 6.22149f, 0.0f, 0.1447f, 0.0f, -0.98948f)),
             new([new(0, 1492, "MOB1_Walk_F_Loop", 45.46667f, 5.73333f, 0.0f, 0.5f), new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 50.73333f, 6.13333f, 0.0f, 1.0f)], new(0.08209f, -0.38812f, 6.04526f, 0.0f, -0.32663f, 0.0f, -0.94515f)),
             new([new(0, 1492, "MOB1_Walk_F_Loop", 45.46667f, 5.73333f, 0.0f, 0.5f), new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 50.73333f, 6.13333f, 0.0f, 1.0f)], new(-0.22385f, -0.38812f, 5.998f, 0.0f, 0.33748f, 0.0f, -0.94133f))],
            [new(2, 1448, "DraggedByFoot", 0.0f, 11.31667f, 5.0f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 11.0f, 3.76667f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 14.46667f, 1.73333f, 0.0f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 15.95f, 1.7f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 17.4f, 1.38333f, 0.5f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 18.55f, 0.98333f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 19.3f, 1.38333f, 1.0f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 20.46667f, 1.31667f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 21.58333f, 1.41667f, 0.0f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 22.86667f, 0.48333f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 23.21667f, 1.08333f, 0.5f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 24.18333f, 0.63333f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 24.71667f, 0.98333f, 1.0f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 25.61667f, 0.31667f, 0.0f, 1.0f), new(2, 1393, "Molly_Electrocution_Ending_Hit", 25.83333f, 0.91667f, 0.0f, 1.0f), new(2, 1396, "Molly_Electrocution_Ending_Idle", 26.65f, 0.41667f, 0.0f, 1.0f), new(2, 1395, "Molly_Electrocution_Ending_Final_Hit", 26.88333f, 5.58333f, 0.0f, 1.0f)]),
        new(Target.Zara, 1, "Inn Cave Fail Ending", 22.26667f,
            [new([new(-1, 1601, "Laying Seizure", 0.0f, 10.0f, 0.0f, 0.5f)], new(1.3903f, 6.22222f, 1.075f, 0.24948f, 0.66164f, -0.66164f, -0.24948f)),
             new([new(-1, 1601, "Laying Seizure", 1.61667f, 10.0f, 0.0f, 0.5f)], new(2.67485f, 6.05011f, 1.017f, 0.24948f, 0.66164f, -0.66164f, -0.24948f)),
             new([new(-1, 1601, "Laying Seizure", 4.21667f, 10.0f, 0.0f, 0.5f)], new(-0.91036f, 7.07655f, 1.229f, -0.04139f, 0.70589f, -0.70589f, 0.04139f)),
             new([new(-1, 1601, "Laying Seizure", 7.31667f, 10.0f, 0.0f, 0.5f)], new(5.26564f, 4.54285f, 1.288f, 0.29519f, 0.64254f, -0.64254f, -0.29519f))],
            [new(-1, 1481, "Idle", 0.0f, 2.0f, 0.0f, 1.0f)]),
        new(Target.Zara, 2, "Inn Hiding Spot Fail Ending", 22.28333f,
            [new([new(3, 840, "Hiding Spot Fail Ending Player 1", 0.0f, 0.03333f, 0.0f, 1.0f)]),
             new([new(3, 841, "Hiding Spot Fail Ending Player 2", 0.0f, 0.03333f, 0.0f, 1.0f)]),
             new([new(3, 842, "Hiding Spot Fail Ending Player 3", 0.0f, 0.03333f, 0.0f, 1.0f)]),
             new([new(3, 843, "Hiding Spot Fail Ending Player 4", 0.0f, 0.03333f, 0.0f, 1.0f)])],
            []),
        new(Target.Zara, 3, "Inn Onsen Fail Ending", 22.28245f,
            [new([new(3, 854, "Zombie_Death_Forward_1", 0.0f, 0.11667f, 1.83333f, 1.0f)]),
             new([new(3, 853, "MOB1_Stand_Relaxed_Death_B", 0.0f, 0.33333f, 3.66667f, 1.0f)]),
             new([new(3, 852, "Zombie_Death_Hit_Back_1", 0.0f, 0.11667f, 1.58333f, 1.0f)]),
             new([new(3, 854, "Zombie_Death_Forward_1", 0.0f, 0.11667f, 1.83333f, 1.0f)])],
            []),
        new(Target.Zara, 0, "Inn Win Ending", 59.01578f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.75f, 6.13333f, 0.0f, 1.0f)], new(0.85425f, 0.132f, 9.59255f, 0.0f, 0.98908f, 0.0f, -0.14735f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 1.35f, 6.13333f, 0.0f, 1.0f)], new(-0.78722f, 0.213f, 11.15171f, 0.0f, 0.99482f, 0.0f, 0.10166f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 5.53333f, 6.13333f, 0.0f, 1.0f)], new(-6.92031f, 0.105f, 4.14224f, 0.0f, 0.59282f, 0.0f, 0.80533f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 12.86667f, 6.13333f, 0.0f, 1.0f)], new(-5.74817f, -0.0091f, 4.14732f, 0.0f, 0.55613f, 0.0f, 0.8311f))],
            [new(3, 836, "Walk", 0.0f, 5.0f, 0.0f, 0.4f), new(3, 844, "ZaraEndingWalkOutOfHole", 1.66667f, 12.66667f, 1.16667f, 0.3f)]),
        new(Target.Sam, 1, "Town Ghost Fail Ending", 22.26667f,
            [new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(-2.28706f, 4.9f, -4.98175f, 0.0f, 0.26149f, 0.0f, 0.96521f)),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(-5.50501f, 4.9f, -0.17386f, 0.0f, 0.66637f, -0.0f, 0.74562f)),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(4.26246f, 4.9f, 1.99604f, -0.0f, -0.7959f, 0.0f, 0.60542f)),
             new([new(0, 1407, "Idle", 0.0f, 3.33333f, 0.0f, 0.1f)], new(-3.3429f, 4.9f, 3.10768f, 0.0f, 0.89899f, -0.0f, 0.43798f))],
            [new(-1, 1503, "Idle1", 0.0f, 10.0f, 0.0f, 1.0f), new(-1, 1605, "IdleSpit2", 9.13333f, 7.66667f, 0.0f, 1.0f)]),
        new(Target.Sam, 2, "Town Graveyard Fail Ending", 22.28245f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 0.01667f, 0.0f, 1.0f)], new(-0.01097f, -2.40577f, -0.307f, -0.4631f, -0.53436f, -0.53436f, -0.4631f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 0.01667f, 0.0f, 1.0f)], new(0.88586f, -2.50843f, 0.01302f, -0.46768f, -0.53176f, -0.48213f, -0.51581f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 0.01667f, 0.0f, 1.0f)], new(1.64768f, -2.81746f, -0.16377f, -0.51324f, -0.49037f, -0.46286f, -0.53093f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 0.01667f, 0.0f, 1.0f)], new(1.84101f, -3.43637f, -0.35178f, -0.59558f, -0.40409f, -0.40832f, -0.56149f))],
            [new(0, 1428, "Digging", 0.0f, 4.83333f, 0.0f, 1.0f)]),
        new(Target.Sam, 3, "Town Saloon Fail Ending", 26.93245f,
            [new([new(3, 854, "Zombie_Death_Forward_1", 1.0f, 0.11667f, 1.83333f, 1.0f)], new(-1.44875f, -1.25f, -1.35073f, 0.0f, 0.99645f, 0.0f, 0.08418f)),
             new([new(4, 832, "Sitting Still", 1.0f, 0.03333f, 0.0f, 1.0f)], new(-0.83782f, 0.09f, -2.96907f, 0.0f, -0.91748f, 0.0f, 0.39778f)),
             new([new(3, 852, "Zombie_Death_Hit_Back_1", 1.0f, 0.11667f, 1.58333f, 1.0f)], new(-1.10165f, -0.18597f, 3.60985f, -0.02519f, 0.0045f, 0.00014f, -0.99967f)),
             new([new(3, 854, "Zombie_Death_Forward_1", 1.0f, 0.11667f, 1.83333f, 1.0f)], new(-4.02584f, 0.19668f, -0.56521f, -0.02172f, -0.88086f, -0.01166f, 0.47273f))],
            [new(4, 833, "Sitting Idle", 1.0f, 0.83333f, 0.0f, 1.0f)]),
        new(Target.Sam, 0, "Town Win Ending", 40.28245f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 3.86667f, 6.13333f, 0.0f, 1.0f)], new(0.65167f, 2.296f, 15.52976f, -0.00141f, -0.63422f, 0.00114f, -0.77315f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 2.96667f, 6.13333f, 0.0f, 1.0f)], new(-0.0918f, 2.20429f, 15.61026f, -0.01555f, -0.63403f, 0.01838f, -0.77293f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 6.13333f, 6.13333f, 0.0f, 1.0f)], new(-1.04418f, 2.16663f, 15.64349f, 0.00683f, -0.63418f, -0.0089f, -0.7731f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 2.21667f, 6.13333f, 0.0f, 1.0f)], new(-1.6109f, 2.36139f, 15.56531f, -0.03186f, -0.63342f, 0.03826f, -0.77221f))],
            [new(4, 845, "EndingLoop", 2.0f, 5.11667f, 0.0f, 1.0f)]),
        new(Target.Nathan, 1, "Slaughterhouse Boar Fail Ending", 16.43333f,
            [new([new(1, 2005, "DieBwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-1.84974f, -0.14101f, 4.81606f, -0.00278f, 0.99407f, 0.00187f, 0.10873f)),
             new([new(1, 2006, "DieFwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-5.34151f, -0.14014f, -1.88132f, -0.00313f, 0.47869f, -0.00121f, 0.87798f)),
             new([new(1, 2005, "DieBwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-6.53431f, -0.14117f, 3.40334f, -0.00333f, 0.82929f, 0.00036f, 0.55882f)),
             new([new(1, 2006, "DieFwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)], new(-4.67801f, -0.14136f, -4.72524f, 0.00303f, -0.41605f, 0.00143f, -0.90934f))],
            [new(5, 792, "Idle3WithJawMovement", 0.0f, 10.29167f, 0.0f, 1.0f)]),
        new(Target.Nathan, 2, "Slaughterhouse Dunker Fail Ending", 27.19912f,
            [new([new(-1, 1588, "Bow Head", 0.0f, 9.86667f, 0.0f, 1.0f), new(5, 797, "Being Electrocuted", 9.06667f, 2.7f, 0.0f, 1.0f)], new(0.411f, -3.719f, -4.09423f, 0.0f, 0.0f, 0.0f, 1.0f)),
             new([new(-1, 1588, "Bow Head", 0.0f, 2.6f, 0.0f, 1.0f)], new(1.99224f, -1.803f, 1.30465f, 0.0f, 0.60772f, 0.0f, -0.79415f)),
             new([new(-1, 1588, "Bow Head", 0.0f, 2.6f, 0.0f, 1.0f)], new(2.75922f, -1.803f, 0.71489f, 0.0f, 0.40863f, 0.0f, -0.9127f)),
             new([new(-1, 1588, "Bow Head", 0.0f, 2.6f, 0.0f, 1.0f)], new(-1.2526f, -1.803f, 0.24893f, 0.0f, -0.46692f, -0.0f, -0.8843f))],
            [new(-1, 1505, "Idle1", 0.01667f, 12.875f, 0.0f, 1.0f)]),
        new(Target.Nathan, 3, "Slaughterhouse Kitchen Fail Ending", 26.76578f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 0.01667f, 0.0f, 1.0f)], new(0.61754f, 0.9773f, -0.949f, 0.5f, -0.5f, -0.5f, 0.5f)),
             new([new(-1, 1588, "Bow Head", 0.0f, 2.6f, 0.0f, 1.0f)], new(-1.42344f, -0.748f, 2.34354f, 0.0f, -1.0f, 0.0f, 0.0f)),
             new([new(-1, 1588, "Bow Head", 0.0f, 2.6f, 0.0f, 1.0f)], new(-0.1917f, -0.748f, 2.34354f, 0.0f, -1.0f, 0.0f, 0.0f)),
             new([new(-1, 1588, "Bow Head", 0.0f, 2.6f, 0.0f, 1.0f)], new(1.2223f, -0.748f, 2.34354f, 0.0f, -1.0f, 0.0f, 0.0f))],
            [new(5, 784, "FailEnding", 0.0f, 15.83333f, 0.0f, 1.0f)]),
        new(Target.Nathan, 0, "Slaughterhouse Win Ending", 49.26578f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 3.86667f, 6.13333f, 0.0f, 1.0f)], new(-0.28735f, -0.08107f, 1.49058f, -0.00146f, 0.99973f, -0.01078f, -0.02041f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 2.96667f, 6.13333f, 0.0f, 1.0f)], new(0.17573f, -0.08107f, 1.53751f, -0.00011f, 0.99454f, -0.01088f, 0.10377f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 6.13333f, 6.13333f, 0.0f, 1.0f)], new(-0.66671f, -0.08107f, 1.75619f, -0.00263f, 0.99155f, -0.01056f, -0.12924f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 2.21667f, 6.13333f, 0.0f, 1.0f)], new(0.64353f, -0.08107f, 1.72493f, 0.00083f, 0.98185f, -0.01085f, 0.18933f))],
            [new(5, 787, "WalkBackwardsLookLeftRight", 9.8f, 7.55f, 0.0f, 1.0f), new(5, 782, "FallingBackwardsWithVerticality", 16.91667f, 6.13333f, 0.45f, 1.0f), new(5, 794, "Falling", 22.55f, 1.25f, 2.33333f, 1.0f), new(5, 794, "Falling", 23.61667f, 3.58333f, 0.0f, 1.0f)]),
        new(Target.April, 1, "Manor Crow Fail Ending", 22.34912f,
            [new([new(1, 2006, "DieFwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)]),
             new([new(1, 2005, "DieBwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)]),
             new([new(1, 2006, "DieFwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)]),
             new([new(1, 2005, "DieBwdEnd", 0.0f, 5.0f, 0.0f, 1.0f)])],
            []),
        new(Target.April, 2, "Manor Grave Fail Ending", 22.43245f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.13333f, 0.0f, 1.0f)], new(-1.51983f, 0.90382f, -0.541f, 0.49239f, 0.5075f, 0.5075f, 0.49239f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.13333f, 0.0f, 1.0f)], new(1.53255f, 1.23672f, -0.95105f, -0.55056f, 0.45797f, 0.35952f, -0.59824f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.13333f, 0.0f, 1.0f)], new(-1.38994f, 1.36131f, -1.464f, 0.57936f, 0.40539f, 0.40539f, 0.57936f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 6.13333f, 0.0f, 1.0f)], new(-1.53737f, 0.18934f, -1.66492f, -0.42599f, -0.5998f, -0.55482f, -0.38852f))],
            [new(-1, 1542, "Idle", 0.0f, 8.9f, 0.0f, 1.0f), new(-1, 1529, "Enrage3_3", 6.28333f, 7.63333f, 0.0f, 1.0f)]),
        new(Target.April, 3, "Manor Mirror Fail Ending", 23.51578f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 0.01667f, 0.0f, 1.0f), new(6, 1114, "PlayerTrappedMirror", 0.0f, 19.56667f, 4.0f, 1.0f)], new(-93.41885f, 0.236f, 114.15342f, 0.0f, -0.42341f, -0.0f, -0.90594f))],
            [new(-1, 1552, "HeadbangingWall2", 0.0f, 12.33333f, 1.66667f, 1.0f)]),
        new(Target.April, 0, "Manor Win Ending", 41.93245f,
            [new([new(6, 1122, "StabNeckIdle", 0.0f, 15.01667f, 0.0f, 1.0f), new(6, 1120, "StabNeck2", 13.56667f, 9.83333f, 0.0f, 1.0f), new(6, 1122, "StabNeckIdle", 22.21667f, 16.0f, 0.0f, 1.0f)], new(0.061f, 0.03603f, 3.74f, 0.0f, 1.0f, 0.0f, 0.0f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 4.18333f, 6.13333f, 0.0f, 1.0f)], new(-0.11133f, -0.06097f, 2.07527f, 0.0f, -0.07878f, 0.0f, 0.99689f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 4.18333f, 6.13333f, 0.0f, 1.0f)], new(0.36564f, -0.04197f, 2.03015f, 0.0f, 0.26754f, 0.0f, -0.96355f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 4.18333f, 6.13333f, 0.0f, 1.0f)], new(-0.56366f, -0.06497f, 1.85234f, 0.0f, 0.18029f, 0.0f, 0.98361f))],
            [new(6, 1108, "WinCrawlingLoop", 0.0f, 11.46667f, 0.0f, 1.0f), new(6, 1115, "WinIdleCrawl1", 10.31667f, 5.71667f, 0.0f, 1.0f), new(6, 1130, "WinIdleCrawl2", 15.75f, 1.03333f, 0.0f, 1.0f)]),
        new(Target.Kai, 1, "Carnival Balloon Fail Ending", 27.94912f,
            [new([new(7, 1199, "Male Standing Pose", 0.18333f, 0.04167f, 0.0f, 1.0f)], new(2.54257f, -1.03526f, -1.08081f, 0.0f, -0.03501f, 0.0f, 0.99939f)),
             new([new(7, 1199, "Male Standing Pose", 0.2f, 0.04167f, 0.0f, 1.0f)], new(3.85147f, -1.03726f, -1.02005f, 0.0f, 0.02553f, 0.0f, -0.99967f)),
             new([new(7, 1199, "Male Standing Pose", 0.16667f, 0.04167f, 0.0f, 1.0f)], new(4.92971f, -1.03126f, -1.21191f, 0.0f, -0.03699f, 0.0f, 0.99932f)),
             new([new(7, 1199, "Male Standing Pose", 0.25f, 0.04167f, 0.0f, 1.0f)], new(1.31749f, -1.03726f, -0.68984f, 0.0f, 0.04991f, 0.0f, -0.99875f))],
            [new(7, 1187, "UnderarmThrow", 0.01667f, 4.71667f, 0.0f, 1.0f), new(-1, 1520, "FullyIdle", 4.01667f, 13.0f, 0.0f, 1.0f)]),
        new(Target.Kai, 2, "Carnival Carousel Fail Ending", 22.34912f,
            [new([new(7, 1207, "Carnival Carousel Player 3 Death", 1.91667f, 0.01667f, 0.0f, 1.0f)], new(0.36899f, -1.2191f, -2.22205f, 0.0f, -0.99971f, 0.0f, -0.02417f)),
             new([new(7, 1206, "Carnival Carousel Player 2 Death", 0.75f, 0.01667f, 0.0f, 1.0f)], new(2.61737f, -1.47332f, -2.1327f, 0.0f, -0.90694f, 0.0f, -0.42126f)),
             new([new(7, 1205, "Carnival Carousel Player 1 Death", 1.1f, 0.01667f, 0.0f, 1.0f)], new(-1.89852f, -1.80102f, 4.64684f, 0.03992f, 0.04526f, 0.06342f, 0.99616f)),
             new([new(7, 1204, "Carnival Carousel Alt Player Death 1", 1.55f, 0.01667f, 0.0f, 1.0f)], new(-0.12681f, 4.27839f, 2.62739f, -0.58398f, 0.33847f, -0.25865f, 0.69101f))],
            [new(7, 1186, "EndingDanceLoop", 0.0f, 11.41667f, 0.0f, 1.0f)]),
        new(Target.Kai, 3, "Carnival Funhouse Fail Ending", 27.03245f,
            [new([new(3, 853, "MOB1_Stand_Relaxed_Death_B", 0.0f, 0.05f, 2.63333f, 1.0f)], new(-2.15094f, -2.11967f, 4.6619f, -0.7166f, 0.03684f, 0.07687f, 0.69226f)),
             new([new(7, 1210, "Zombie_Death_Back_Mid_1", 0.66667f, 0.03333f, 2.68333f, 1.0f)], new(2.88705f, -2.03653f, 2.68883f, 0.69491f, 0.00395f, -0.00752f, -0.71905f)),
             new([new(7, 1208, "Zombie_Death_Hit_Back_1_IPC", 0.61667f, 3.66667f, 2.36667f, 1.0f)], new(-2.91272f, -2.19502f, 2.61536f, -0.69188f, -0.00353f, -0.00056f, 0.72201f)),
             new([new(7, 1209, "Zombie_Death_Hit_Left_1_End_IPC", 0.8f, 1.1f, 1.63333f, 1.0f)], new(2.37174f, 1.9014f, 2.89527f, -0.50211f, 0.52494f, -0.47609f, -0.49564f))],
            [new(-1, 1901, "Idle4_1", 0.0f, 7.68333f, 1.7f, 1.0f), new(7, 1198, "Idle2_1", 6.81667f, 6.85f, 1.08333f, 1.0f), new(-1, 1520, "FullyIdle", 12.83333f, 2.16667f, 0.0f, 1.0f)]),
        new(Target.Kai, 0, "Carnival Win Ending", 41.99568f,
            [new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.0f, 31.0f, 0.0f, 1.0f)], new(-0.03254f, -0.1056f, 1.99144f, 0.023f, 0.15304f, 0.00034f, 0.98795f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.2f, 31.0f, 0.0f, 1.0f)], new(0.28941f, -0.047f, 1.90271f, 0.0f, -0.05134f, 0.0f, 0.99868f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 0.5f, 31.0f, 0.0f, 1.0f)], new(-0.07496f, -0.047f, 2.34814f, 0.0f, 0.34369f, 0.0f, 0.93908f)),
             new([new(0, 1476, "MOB1_Stand_Relaxed_Idle_v2", 1.48333f, 31.0f, 0.0f, 1.0f)], new(-0.05279f, -0.047f, 1.98317f, -0.0f, 0.38526f, 0.0f, -0.92281f))],
            [new(7, 1195, "WinExhausted", 0.0f, 15.25f, 2.85f, 1.0f), new(7, 1192, "WinDeath", 12.68333f, 12.2299f, 1.4701f, 1.0f)]),
    ];
}

// Transforms are local to the monster or its pickup anchor, in Cultist rig units.
// A finger follower supplies position only. An animated pickup socket owns its own rotation.
internal readonly record struct VictimPose(float X, float Y, float Z, float Pitch = 0, float Yaw = 180, float Roll = 0);

internal sealed record Interaction(Target Map, PreviewScene Scene, string Controller, string Victim,
    string Monster, float Contact = 0, string Anchor = null, string SocketClip = null,
    string Before = null, string[] After = null)
{
    // ExecuteEvent and animation events from the original monster clips. Never
    // dispatch them to a live controller, including when seeking or looping.
    internal const float Step = 1f / 60;
    internal static int FallFrame(float elapsed) => Math.Max(0, (int)MathF.Floor(elapsed / Step));
    // SurvivalCultist's serialized GenericIKLookAtTarget drives only the head.
    internal static (float Weight, float Body, float Eyes) NeckLook => (1f, 0f, 0f);
    internal const float NeckBreak = 3.9911542f;
    internal const float ShowBat = 2.7862854f;
    internal const float HideBat = 10.130649f;
    internal bool BatVisible(float time) => BatAttack && time >= ShowBat && time < HideBat;
    internal const float FirstHit = 4.6438093f;
    internal const float SecondHit = 5.9012103f;
    internal const float Drop = 9.23291f;
    internal bool TurnsHead(float time) => Map == Target.Sam && time >= NeckBreak;
    internal bool BatAttack => Map == Target.Kai && Monster == "KnockoutConfetti2";
    internal float Release => BatAttack ? FirstHit : Map == Target.April ? Drop : float.PositiveInfinity;
    internal bool NeedsRig => Map == Target.Sam || float.IsFinite(Release);
    internal const string Socket = "Player Picked Up Anchor";
    internal bool Attached(float seconds) => Anchor != null && seconds >= Contact && seconds < Release;
    internal VictimPose Placement(float seconds) => (Map, Attached(seconds)) switch
    {
        (Target.Anna, true) => new(.041f, -1.435f, .301f, 16.723f, -154.714f, 1.028f),
        (Target.Molly, true) => new(-.05f, -.715f, -.121f),
        (Target.Zara, true) => new(.156f, .046f, .737f),
        (Target.Sam, true) => new(.084f, -1.371f, .276f, 16.723f, -154.714f, 1.028f),
        (Target.Kai, true) => new(.104f, -1.576f, -.023f),
        (Target.Kai, false) => new(.096f, -.01f, 1.022f),
        (Target.April, _) => new(0, 0, 1.335f),
        (Target.Nathan, _) => new(0, -.01f, SocketClip == null ? .2f : 1f),
        _ => new(0, 0, 1.25f)
    };

    internal string[] BodyClips => [.. Before == null ? Array.Empty<string>() : new[] { Before }, Victim, .. After ?? []];

    internal (int Index, float Time) BodyAt(float seconds, float[] lengths)
    {
        if (seconds < Contact) return (0, Before == null ? 0 : seconds);
        int index = Before == null ? 0 : 1;
        float time = seconds - Contact;
        while (index + 1 < lengths.Length && time >= lengths[index])
            time -= lengths[index++];
        return (index, time);
    }

    public static readonly Interaction[] All =
    [
        new(Target.Anna, PreviewScene.Grab, "HangingPlayerController", "Hanging", "Lift Player", .6333333f, "mixamorig:RightHandMiddle2", Before: "Idle1"),
        new(Target.Anna, PreviewScene.Carry, "HangingPlayerController", "Hanging", "Zombie_HyperChase_1_Loop", 0, "mixamorig:RightHandMiddle2"),
        new(Target.Molly, PreviewScene.Grab, "BeingDraggedController", "BeingDragged", "RunAndDrag", .6666667f, "f_middle_02_R", Before: "Idle1"),
        new(Target.Molly, PreviewScene.Carry, "BeingDraggedController", "BeingDragged", "RunAndDrag_Loop", 0, "f_middle_02_R"),
        new(Target.Zara, PreviewScene.Grab, "ZaraKnockoutPlayer", "Dying Backwards", "CarryPlayer", 0, Socket, "ZaraPlayerPickedUp", After: ["Laying Seizure Ground"]),
        new(Target.Zara, PreviewScene.Carry, "ZaraKnockoutPlayer", "Laying Seizure Ground", "CarryRun", 0, Socket, "ZaraPlayerPickedUp"),
        new(Target.Zara, PreviewScene.Execution, "ZaraKnockoutPlayer", "Dying Backwards", "Knockout", 0, Socket, "ZaraPlayerPickedUp", After: ["Laying Seizure Ground"]),
        new(Target.Sam, PreviewScene.Execution, "HangingPlayerController", "Hanging", "KillSequence", 1.0167246f, "Ragdoll Anchor", Before: "Idle1"),
        new(Target.Nathan, PreviewScene.Execution, "NathanKnockoutPlayer", "Stumble Backwards", "KillSequence_InPlace",
            After: ["Laying Seizure Ground Start", "Laying Seizure Ground"]),
        new(Target.Nathan, PreviewScene.Execution, "NathanVentKnockoutPlayer", "Laying Seizure Flipped", "VentKill_InPlace", .6481481f, Socket, "NathanVentPlayerPickedUp", "CrawlIdle"),
        new(Target.April, PreviewScene.Execution, "AprilKnockoutPlayer", "PlayerDeath1", "KillSequence"),
        new(Target.April, PreviewScene.Execution, "AprilKnockoutPlayer", "PlayerDeath2", "KillSequence"),
        new(Target.Kai, PreviewScene.Execution, "HangingPlayerController", "Hanging", "KnockoutConfetti2", 1.3859985f, "mixamorig:LeftHand4Finger2", Before: "Idle1"),
        new(Target.Kai, PreviewScene.Execution, "HangingPlayerController", "Hanging", "KnockoutFire1")
    ];
}

internal sealed record PreviewSequence(PreviewScene Scene, Interaction Action = null, Ending Ending = null)
{
    internal static readonly Target[] Maps =
        [Target.Anna, Target.Molly, Target.Zara, Target.Sam, Target.Nathan, Target.April, Target.Kai];

    internal static PreviewSequence[] For(Target map) =>
    [
        .. Interaction.All.Where(a => a.Map == map).Select(a => new PreviewSequence(a.Scene, a)),
        new(PreviewScene.Crawl),
        .. UI.Ending.All.Where(e => e.Map == map).OrderBy(e => e.Number)
            .Select(e => new PreviewSequence(e.Number == 0 ? PreviewScene.Victory : PreviewScene.Defeat, Ending: e))
    ];

    internal bool Paired => Action != null;
    internal int Seats => Ending?.Players.Length ?? 1;
}
