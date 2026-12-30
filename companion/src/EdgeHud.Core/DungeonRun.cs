using System.Text;

namespace EdgeHud.Core;

/// <param name="Rare">Rare or optional, so a run is finished without it.</param>
/// <param name="Side">Alliance or Horde when only that side can fight it.</param>
/// <param name="X">Where it stands on the map picture, from 0 to 1. The same goes for <paramref name="Y"/>.</param>
public sealed record GuideBoss(string Name, bool Rare, string? Side, IReadOnlyList<long>? Encounters, double? X = null, double? Y = null);

public sealed record GuideSpot(double X, double Y);

public sealed record GuidePicture(int Width, int Height);

/// <summary>A dungeon, or one wing of it.</summary>
/// <param name="Instance">The game's id for it. Wings share one.</param>
/// <param name="Maps">The game's map ids of this wing, when they tell it apart.</param>
public sealed record DungeonGuide(string Name, long Instance, IReadOnlyList<long>? Maps, IReadOnlyList<long>? Quests, IReadOnlyList<GuideBoss>? Bosses, GuidePicture? Map, GuideSpot? Entrance);

/// <param name="KilledAfter">Seconds after the first pull. Null while it is alive.</param>
public sealed record DungeonBoss(string Name, bool Rare, int? KilledAfter, double? X, double? Y);

/// <param name="FinishedAfter">When the last boss that counts died, in seconds after the first pull.</param>
public sealed record DungeonWing(string Key, string Name, IReadOnlyList<DungeonBoss> Bosses, IReadOnlyList<long> Quests, int? FinishedAfter, GuidePicture? Map, GuideSpot? Entrance);

/// <summary>What the HUD shows while the character is in a dungeon.</summary>
/// <param name="Started">The first pull, in seconds since 1970. Null before it.</param>
/// <param name="Xp">Gained in the dungeon. Null when unknown, like <paramref name="Money"/>, which is in copper.</param>
/// <param name="Here">The key of the wing this seems to be. Null when nothing gives it away.</param>
/// <param name="Wings">One for most dungeons, none without a guide.</param>
public sealed record DungeonRun(long Instance, string? Name, long? Started, long? Xp, long? Money, string? Here, IReadOnlyList<DungeonWing> Wings)
{
    /// <summary>Null outside of dungeons.</summary>
    public static DungeonRun? For(IReadOnlyDictionary<string, DungeonGuide> guides, RunSnapshot? run, KillsSnapshot? kills, string? side)
    {
        if (run?.Instance is not { } instance) return null;
        // The two travel separately, so the kills can still be those of the run before.
        if (kills is null || kills.Instance != instance || kills.Started != run.Started) kills = null;
        var wings = guides.Where(g => g.Value.Instance == instance).OrderBy(g => g.Value.Name, StringComparer.Ordinal)
            .Select(g => Wing(g.Key, g.Value, kills, side)).ToList();
        // The latest kill says more than the map, which the game doesn't have for every wing.
        var here = wings.Count < 2 ? null : wings.SelectMany(w => w.Bosses.Where(b => b.KilledAfter is not null).Select(b => (w.Key, b.KilledAfter)))
            .OrderByDescending(k => k.KilledAfter).FirstOrDefault().Key
            ?? wings.FirstOrDefault(w => run.Map is { } map && guides[w.Key].Maps?.Contains(map) == true)?.Key;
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
        return kills.Encounters.Where(k => boss.Encounters?.Contains(k.Id) == true).Concat(kills.Names.Where(k => k.Id == sum))
            .Select(k => (int?)k.After).Min();
    }

    /// <summary>The addon sends this instead of the name of everything that died.</summary>
    public static uint NameSum(string name) => Encoding.UTF8.GetBytes(name).Aggregate(0u, (sum, b) => unchecked(sum * 31 + b));
}
