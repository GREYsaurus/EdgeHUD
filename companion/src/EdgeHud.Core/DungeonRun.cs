using System.Text;

namespace EdgeHud.Core;

// Rare: Rare or optional, so a run is finished without it
// Side: Alliance or Horde when only that side can fight it
// X: Where it stands on the map picture, from 0 to 1. The same goes for Y.
public sealed record GuideBoss(string Name, bool Rare, string? Side, IReadOnlyList<long>? Encounters, double? X = null, double? Y = null);

public sealed record GuideSpot(double X, double Y);

public sealed record GuidePicture(int Width, int Height);

// A dungeon, or one wing of it
// Instance: The game's id for it. Wings share one.
// Maps: The game's map ids of this wing, when they tell it apart
public sealed record DungeonGuide(string Name, long Instance, IReadOnlyList<long>? Maps, IReadOnlyList<long>? Quests, IReadOnlyList<GuideBoss>? Bosses, GuidePicture? Map, GuideSpot? Entrance);

// KilledAfter: Seconds after the first pull. Null while it is alive.
public sealed record DungeonBoss(string Name, bool Rare, int? KilledAfter, double? X, double? Y);

// FinishedAfter: When the last boss that counts died, in seconds after the first pull
public sealed record DungeonWing(string Key, string Name, IReadOnlyList<DungeonBoss> Bosses, IReadOnlyList<long> Quests, int? FinishedAfter, GuidePicture? Map, GuideSpot? Entrance);

// What the HUD shows while the character is in a dungeon
// Started: The first pull, in seconds since 1970. Null before it.
// Xp: Gained in the dungeon. Null when unknown, like Money, which is in copper.
// Here: The key of the wing this seems to be. Null when nothing gives it away.
// Wings: One for most dungeons, none without a guide
public sealed record DungeonRun(long Instance, string? Name, long? Started, long? Xp, long? Money, string? Here, IReadOnlyList<DungeonWing> Wings)
{
    // Null outside of dungeons
    public static DungeonRun? For(IReadOnlyDictionary<string, DungeonGuide> guides, RunSnapshot? run, KillsSnapshot? kills, string? side)
    {
        if (run?.Instance is not { } instance) return null;
        // The two travel separately, so the kills can still be those of the run before.
        if (kills is null || kills.Instance != instance || kills.Started != run.Started) kills = null;
        var ours = guides.Where(g => g.Value.Instance == instance).OrderBy(g => g.Value.Name, StringComparer.Ordinal);
        var wings = new List<DungeonWing>();
        foreach (var guide in ours) wings.Add(Wing(guide.Key, guide.Value, kills, side));
        string? here = null;
        if (wings.Count > 1)
        {
            // The latest kill says more than the map, which the game doesn't have for every wing.
            int? latest = null;
            foreach (var wing in wings)
            {
                foreach (var boss in wing.Bosses)
                {
                    if (boss.KilledAfter is null) continue;
                    if (latest is null || boss.KilledAfter > latest)
                    {
                        latest = boss.KilledAfter;
                        here = wing.Key;
                    }
                }
            }
            if (here is null && run.Map is { } map)
            {
                foreach (var wing in wings)
                {
                    if (guides[wing.Key].Maps?.Contains(map) != true) continue;
                    here = wing.Key;
                    break;
                }
            }
        }
        return new DungeonRun(instance, run.Name, run.Started, run.Xp, run.Money, here, wings);
    }

    private static DungeonWing Wing(string key, DungeonGuide guide, KillsSnapshot? kills, string? side)
    {
        var bosses = (guide.Bosses ?? []).Where(b => b.Side is null || side is null || b.Side == side)
            .Select(b => new DungeonBoss(b.Name, b.Rare, KilledAfter(b, kills), b.X, b.Y)).ToList();
        var needed = bosses.Where(b => !b.Rare).ToList();
        var finished = needed.Count > 0 && needed.All(b => b.KilledAfter is not null) ? needed.Max(b => b.KilledAfter) : null;
        return new DungeonWing(key, guide.Name, bosses, guide.Quests ?? [], finished, guide.Map, guide.Entrance);
    }

    private static int? KilledAfter(GuideBoss boss, KillsSnapshot? kills)
    {
        if (kills is null) return null;
        var sum = NameSum(boss.Name);
        int? first = null;
        foreach (var kill in kills.Encounters)
        {
            if (boss.Encounters?.Contains(kill.Id) != true) continue;
            if (first is null || kill.After < first) first = kill.After;
        }
        foreach (var kill in kills.Names)
        {
            if (kill.Id != sum) continue;
            if (first is null || kill.After < first) first = kill.After;
        }
        return first;
    }

    // The addon sends this instead of the name of everything that died
    public static uint NameSum(string name) => Encoding.UTF8.GetBytes(name).Aggregate(0u, (sum, b) => unchecked(sum * 31 + b));
}
