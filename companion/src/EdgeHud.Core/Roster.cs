namespace EdgeHud.Core;

/// <summary>A character as it was when it was last played. Null means that was never readable.</summary>
public sealed record KnownCharacter
{
    public required string Name { get; init; }
    public required string Realm { get; init; }
    public string? Class { get; init; }
    public int? Level { get; init; }
    public int? LevelCap { get; init; }
    public long? XpMax { get; init; }
    public long? Rested { get; init; }
    /// <summary>In copper.</summary>
    public long? Money { get; init; }
    public string? Home { get; init; }
    /// <summary>As in <see cref="CooldownsSnapshot"/>.</summary>
    public long? Hearthstone { get; init; }
    public IReadOnlyList<Profession>? Professions { get; init; }
    public IReadOnlyList<Craft>? Crafts { get; init; }
    /// <summary>In seconds since 1970.</summary>
    public long LastSeen { get; init; }

    public string Key => KeyOf(Name, Realm);
    public static string KeyOf(string name, string realm) => $"{name}-{realm}";
}

/// <summary>Remembers every character that was played. Not safe to share between threads; <see cref="HudEngine"/> guards it.</summary>
public sealed class Roster
{
    private readonly Dictionary<string, KnownCharacter> _characters = [];

    /// <summary>The most recently played first.</summary>
    public IReadOnlyList<KnownCharacter> All => [.. _characters.Values.OrderByDescending(c => c.LastSeen).ThenBy(c => c.Key, StringComparer.Ordinal)];

    public void Load(IEnumerable<KnownCharacter> characters)
    {
        foreach (var c in characters) _characters[c.Key] = c;
    }

    public bool Forget(string key) => _characters.Remove(key);

    /// <summary>Values that are hidden right now keep what was known.</summary>
    public void See(CharacterSnapshot now, StatusSnapshot? vitals, ProfessionsSnapshot? professions, CooldownsSnapshot? cooldowns, DateTimeOffset at)
    {
        if (now is not { Name: { Length: > 0 } name, Realm: { } realm }) return;
        var key = KnownCharacter.KeyOf(name, realm);
        var c = _characters.GetValueOrDefault(key) ?? new KnownCharacter { Name = name, Realm = realm };
        _characters[key] = c with
        {
            Class = now.Class ?? c.Class,
            Level = now.Level ?? c.Level,
            LevelCap = now.LevelCap ?? c.LevelCap,
            XpMax = now.XpMax ?? c.XpMax,
            Rested = now.Rested ?? c.Rested,
            Money = vitals?.Money ?? c.Money,
            Professions = professions?.Known ?? c.Professions,
            Home = cooldowns?.Home ?? c.Home,
            Hearthstone = cooldowns?.Hearthstone ?? c.Hearthstone,
            Crafts = cooldowns?.Crafts ?? c.Crafts,
            LastSeen = at.ToUnixTimeSeconds(),
        };
    }
}
