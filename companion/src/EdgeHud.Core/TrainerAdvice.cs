using System.Text.RegularExpressions;

namespace EdgeHud.Core;

// Which of the trainer's spells the guide says to buy
// Spells: Null while the trainer's list is unknown
// NextLevel: The next level at which the guide has something to buy
public sealed partial record TrainerAdvice(IReadOnlyList<TrainerSpell>? Spells, int? NextLevel)
{
    // Null without a guide, which leaves the trainer's own count
    public static TrainerAdvice? For(ClassGuide? guide, int? level, IReadOnlyList<TrainerSpell>? trainer)
    {
        if (guide?.Training is not { Count: > 0 } training || level is not { } now) return null;
        var wanted = new List<Wanted>();
        int? nextLevel = null;
        foreach (var row in training)
        {
            if (row.Level <= now) wanted.AddRange(Parse(row));
            else if (!string.IsNullOrWhiteSpace(row.Buy) && (nextLevel is null || row.Level < nextLevel)) nextLevel = row.Level;
        }
        if (trainer is null) return new TrainerAdvice(null, nextLevel);
        var toBuy = trainer.Where(s => wanted.Any(w => w.Matches(s, wanted))).ToList();
        return new TrainerAdvice(toBuy, nextLevel);
    }

    private enum Kind { Spell, NewRank, Teleport, AnythingBought }

    private sealed record Wanted(Kind Kind, string Name, int? From, int? To, int Level)
    {
        public bool Matches(TrainerSpell s, List<Wanted> all) => Kind switch
        {
            Kind.Teleport => s.Level == Level && s.Name.StartsWith("Teleport:", StringComparison.OrdinalIgnoreCase),
            Kind.AnythingBought => s.Level == Level && all.Any(w => w.Kind is Kind.Spell or Kind.NewRank && w.IsNamed(s)),
            Kind.NewRank => s.Level == Level && IsNamed(s),
            _ => IsNamed(s) && HasRank(s),
        };

        private bool IsNamed(TrainerSpell s) => Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase);

        // Where only one side names a rank, the level tells which rank is meant.
        private bool HasRank(TrainerSpell s) => (From, s.Rank) switch
        {
            (null, null or 1) => true,
            ({ } from, { } rank) => rank >= from && rank <= (To ?? from),
            _ => s.Level == Level,
        };
    }

    // Guides are written for people: "Fear 2, Shadow Bolt 3–5 (for procs). Class quest: Imp". Quest rewards
    // stay in the list, because the trainer never offers them
    private static IEnumerable<Wanted> Parse(GuideTraining row)
    {
        foreach (var piece in Separators().Split(Brackets().Replace(row.Buy ?? "", "")))
        {
            var text = Source().Replace(piece, "").Trim();
            if (text.Length == 0) continue;
            if (text.Contains("new ranks of anything", StringComparison.OrdinalIgnoreCase)) yield return new(Kind.AnythingBought, "", null, null, row.Level);
            else if (text.Contains("city teleport", StringComparison.OrdinalIgnoreCase)) yield return new(Kind.Teleport, "", null, null, row.Level);
            else if (NewRank().Match(text) is { Success: true } newRank) yield return new(Kind.NewRank, newRank.Groups[1].Value, null, null, row.Level);
            else
            {
                var m = Ranked().Match(text);
                int? Number(int group) => m.Groups[group].Success ? int.Parse(m.Groups[group].ValueSpan) : null;
                yield return new(Kind.Spell, m.Groups[1].Value, Number(2), Number(3), row.Level);
            }
        }
    }

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex Brackets();

    // Not every colon: some spells have one in their name.
    [GeneratedRegex(@"^.*\b(quest|trainer):", RegexOptions.IgnoreCase)]
    private static partial Regex Source();

    [GeneratedRegex(@"[,.;](?:\s+|$)")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^(.+?)['’]s new rank$", RegexOptions.IgnoreCase)]
    private static partial Regex NewRank();

    [GeneratedRegex(@"^(.+?)(?: (\d{1,2})(?:[–-](\d{1,2}))?)?$")]
    private static partial Regex Ranked();
}
