using System.Text.Json;

namespace EdgeHud.Core;

/// <summary>Levels at which to take one talent. The later ones are for characters without early talents.</summary>
public sealed record GuideTalent(int From, int To, string Name, string? Rank, int LaterFrom, int LaterTo);

public sealed record GuideTraining(int Level, string? Buy, string? Skip);

public sealed record GuideNote(string Topic, string Text);

public sealed record ClassGuide(IReadOnlyList<GuideTalent>? Talents, IReadOnlyList<GuideTraining>? Training, IReadOnlyList<GuideNote>? Notes);

/// <summary>Leveling guides per class token, from an optional guides.json that isn't part of the project.</summary>
public sealed class GuideBook
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, ClassGuide> _guides = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Why the file could not be used, or null.</summary>
    public string? Problem { get; private init; }

    public int Count => _guides.Count;

    public ClassGuide? For(string? characterClass) => characterClass is null ? null : _guides.GetValueOrDefault(characterClass);

    public static GuideBook Load(string path)
    {
        if (!File.Exists(path)) return new GuideBook();
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new GuideBook { Problem = e.Message };
        }
    }

    public static GuideBook Parse(string json)
    {
        var book = new GuideBook();
        foreach (var (name, guide) in JsonSerializer.Deserialize<Dictionary<string, ClassGuide?>>(json, Json) ?? [])
            if (guide is not null) book._guides[name] = guide;
        return book;
    }
}
