using System.Text.Json;

namespace EdgeHud.Core;

/// <summary>Levels at which to take one talent. The later ones are for characters without early talents.</summary>
public sealed record GuideTalent(int From, int To, string Name, string? Rank, int LaterFrom, int LaterTo);

public sealed record GuideTraining(int Level, string? Buy, string? Skip);

public sealed record GuideNote(string Topic, string Text);

public sealed record ClassGuide(IReadOnlyList<GuideTalent>? Talents, IReadOnlyList<GuideTraining>? Training, IReadOnlyList<GuideNote>? Notes);

public sealed record GuideMaterial(string Name, int Count, long? Id = null);

/// <summary>What raises a profession between two skill levels.</summary>
/// <param name="Crafts">How many it takes on average for the whole step. Null for gathering.</param>
/// <param name="Materials">For all of those crafts together.</param>
/// <param name="Source">Where the recipe comes from.</param>
public sealed record ProfessionStep(int From, int To, string Name, int? Crafts, IReadOnlyList<GuideMaterial>? Materials, string? Source, string? Where, string? Note,
    long? Recipe = null, IReadOnlyList<GuidePlace>? LearnFrom = null);

/// <param name="Side">Alliance or Horde, or null when both can go there.</param>
public sealed record GuidePlace(string Name, string? Zone, string? Side);

/// <param name="Cap">The skill at which the rank before it stops.</param>
/// <param name="Skill">The skill it needs, when known. The same goes for the character's <paramref name="Level"/>.</param>
public sealed record ProfessionRank(string Name, int Cap, int? Skill, int? Level, string? How);

public sealed record ProfessionGuide(string? Name, IReadOnlyList<ProfessionRank>? Ranks, IReadOnlyList<ProfessionStep>? Steps);

/// <summary>Guides by name, from an optional file that isn't part of the project.</summary>
public sealed class GuideBook<T> where T : class
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, T> _guides = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Why the file could not be used, or null.</summary>
    public string? Problem { get; private init; }

    public int Count => _guides.Count;

    public IReadOnlyDictionary<string, T> All => _guides;

    public T? For(string? name) => name is null ? null : _guides.GetValueOrDefault(name);

    public static GuideBook<T> Load(string path)
    {
        if (!File.Exists(path)) return new GuideBook<T>();
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new GuideBook<T> { Problem = e.Message };
        }
    }

    public static GuideBook<T> Parse(string json)
    {
        var book = new GuideBook<T>();
        foreach (var (name, guide) in JsonSerializer.Deserialize<Dictionary<string, T?>>(json, Json) ?? [])
            if (guide is not null) book._guides[name] = guide;
        return book;
    }
}
