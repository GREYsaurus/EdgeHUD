namespace EdgeHud.Core;

public enum HudStatus
{
    // The game window isn't there
    NotRunning,
    // The game is running but no readable strip has been seen yet
    Waiting,
    Live,
    // There was data, but the addon has stopped updating it
    Stale,
}

// Total: Quests in the log. Those not in Known are still on their way.
// Known: In log order. Null when the log could not be read.
public sealed record QuestLogView(int Total, IReadOnlyList<QuestSnapshot>? Known)
{
    // XP from turning in every finished quest. Null while part of it is unknown, so it is never too low.
    public long? ReadyXp
    {
        get
        {
            if (Known is null || Known.Count < Total) return null;
            long total = 0;
            foreach (var quest in Known)
            {
                if (quest is not { Ready: true, Failed: false }) continue;
                if (quest.Xp is null) return null;
                total += quest.Xp.Value;
            }
            return total;
        }
    }
}

// null = the addon hasn't sent it yet
public sealed record HudView(HudStatus Status, double? AgeSeconds, CharacterSnapshot? Character, XpRates? Rates, StatusSnapshot? Vitals, QuestLogView? Quests, IReadOnlyList<TrainerSpell>? Trainer, ProfessionsSnapshot? Professions, MaterialsSnapshot? Materials, RecipesSnapshot? Recipes, RunSnapshot? Run, KillsSnapshot? Kills, StepSnapshot? Step, CooldownsSnapshot? Cooldowns, WindowSnapshot? Window);

public sealed record DecodeStats(long Captures, long Accepted, long Repeats, IReadOnlyDictionary<Reject, long> Rejected, byte? Sequence, Reject LastResult);

// Everything between captured pixels and what the HUD shows. Safe to call from several threads.
public sealed class HudEngine(TimeProvider clock)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(6);

    private readonly Lock _lock = new();
    private readonly StripDecoder _decoder = new();
    private readonly MessageAssembler _assembler = new();
    private readonly Dictionary<string, XpTracker> _trackers = [];
    private readonly Dictionary<Reject, long> _rejected = [];
    private long _captures, _accepted, _repeats;
    private Reject _lastResult;
    private byte? _sequence;
    private bool _gameRunning;
    private DateTimeOffset _lastFresh;
    private CharacterSnapshot? _character;
    private XpTracker? _tracker;
    private StatusSnapshot? _vitals;
    private QuestListSnapshot? _questList;
    private TrainerSnapshot? _trainer;
    private ProfessionsSnapshot? _professions;
    private MaterialsSnapshot? _materials;
    private RecipesSnapshot? _recipes;
    private RunSnapshot? _run;
    private KillsSnapshot? _kills;
    private StepSnapshot? _step;
    private CooldownsSnapshot? _cooldowns;
    private WindowSnapshot? _window;
    private readonly Roster _roster = new();
    private readonly Dictionary<uint, QuestSnapshot> _quests = [];

    public void SetGameRunning(bool running)
    {
        lock (_lock)
        {
            if (_gameRunning && !running)
            {
                // A new game process starts from nothing; the XP session itself carries on.
                _character = null;
                _tracker = null;
                _sequence = null;
                ForgetDetails();
            }
            _gameRunning = running;
        }
    }

    // Feeds one captured image, with the strip expected at (x, y)
    public Reject Process(PixelImage image, int x, int y)
    {
        lock (_lock)
        {
            _captures++;
            var result = _decoder.Decode(image, x, y, out var frame);
            if (result == Reject.None && frame!.Sequence == _sequence)
            {
                _repeats++;
                return _lastResult = result;
            }
            if (result == Reject.None) result = Accept(frame!);
            if (result != Reject.None) _rejected[result] = _rejected.GetValueOrDefault(result) + 1;
            return _lastResult = result;
        }
    }

    private Reject Accept(Frame frame)
    {
        var message = _assembler.Add(frame);
        if (message is not null)
        {
            if (!Take(frame.Type, message)) return Reject.BadPayload;
            if (_character is { } c) _roster.See(c, _vitals, _professions, _cooldowns, clock.GetUtcNow());
        }
        _accepted++;
        _sequence = frame.Sequence;
        _lastFresh = clock.GetUtcNow();
        return Reject.None;
    }

    private bool Take(byte type, byte[] message)
    {
        switch (type)
        {
            case Protocol.CharacterMessage:
                if (Protocol.DecodeCharacter(message) is not { } character) return false;
                if (Differs(_character?.Name, character.Name) || Differs(_character?.Realm, character.Realm)) ForgetDetails();
                _character = character;
                _tracker = null;
                if (character.Name is { Length: > 0 } name)
                {
                    var key = $"{name}-{character.Realm}";
                    if (!_trackers.TryGetValue(key, out _tracker)) _trackers[key] = _tracker = new XpTracker();
                    _tracker.Add(character, clock.GetUtcNow());
                }
                return true;
            case Protocol.StatusMessage:
                if (Protocol.DecodeStatus(message) is not { } vitals) return false;
                if (!IsCurrent(vitals.Owner)) return true;
                _vitals = vitals;
                if (vitals.Money is { } money) _tracker?.AddMoney(money);
                return true;
            case Protocol.QuestMessage:
                if (Protocol.DecodeQuest(message) is not { } quest) return false;
                _quests[quest.Id] = quest;
                return true;
            case Protocol.QuestListMessage:
                if (Protocol.DecodeQuestList(message) is not { } list) return false;
                if (!IsCurrent(list.Owner)) return true;
                _questList = list;
                foreach (var gone in _quests.Keys.Except(list.Ids ?? []).ToList()) _quests.Remove(gone);
                return true;
            case Protocol.TrainerMessage:
                if (Protocol.DecodeTrainer(message) is not { } trainer) return false;
                if (IsCurrent(trainer.Owner)) _trainer = trainer;
                return true;
            case Protocol.ProfessionsMessage:
                if (Protocol.DecodeProfessions(message) is not { } professions) return false;
                if (IsCurrent(professions.Owner)) _professions = professions;
                return true;
            case Protocol.MaterialsMessage:
                if (Protocol.DecodeMaterials(message) is not { } materials) return false;
                if (IsCurrent(materials.Owner)) _materials = materials;
                return true;
            case Protocol.RecipesMessage:
                if (Protocol.DecodeRecipes(message) is not { } recipes) return false;
                if (IsCurrent(recipes.Owner)) _recipes = recipes;
                return true;
            case Protocol.RunMessage:
                if (Protocol.DecodeRun(message) is not { } run) return false;
                if (IsCurrent(run.Owner)) _run = run;
                return true;
            case Protocol.KillsMessage:
                if (Protocol.DecodeKills(message) is not { } kills) return false;
                if (IsCurrent(kills.Owner)) _kills = kills;
                return true;
            case Protocol.StepMessage:
                if (Protocol.DecodeStep(message) is not { } step) return false;
                if (IsCurrent(step.Owner)) _step = step;
                return true;
            case Protocol.CooldownsMessage:
                if (Protocol.DecodeCooldowns(message) is not { } cooldowns) return false;
                if (IsCurrent(cooldowns.Owner)) _cooldowns = cooldowns;
                return true;
            case Protocol.WindowMessage:
                if (Protocol.DecodeWindow(message) is not { } window) return false;
                if (IsCurrent(window.Owner)) _window = window;
                return true;
            default:
                return true; // from a newer addon
        }
    }

    // A hidden name says nothing about who it is
    private static bool Differs(string? before, string? now) => before is not null && now is not null && before != now;

    // After a character switch a missed frame could leave the previous character on display
    private bool IsCurrent(string? owner) => _character is { } c && c.Name == owner;

    private void ForgetDetails()
    {
        _vitals = null;
        _questList = null;
        _trainer = null;
        _professions = null;
        _materials = null;
        _recipes = null;
        _run = null;
        _kills = null;
        _step = null;
        _cooldowns = null;
        _window = null;
        _quests.Clear();
    }

    public void ResetSession()
    {
        lock (_lock)
        {
            _tracker?.Reset();
            if (_character is { } c) _tracker?.Add(c, _lastFresh);
            if (_vitals?.Money is { } money) _tracker?.AddMoney(money);
        }
    }

    public void LoadCharacters(IEnumerable<KnownCharacter> characters)
    {
        lock (_lock) _roster.Load(characters);
    }

    // Every character that was played, the current one included
    public IReadOnlyList<KnownCharacter> Characters()
    {
        lock (_lock) return _roster.All;
    }

    // For a character that was deleted. One that is played again comes back by itself.
    public void ForgetCharacter(string key)
    {
        lock (_lock) _roster.Forget(key);
    }

    // All but the one being played
    public IReadOnlyList<KnownCharacter> OtherCharacters()
    {
        lock (_lock) return [.. _roster.All.Where(c => _character is not { } now || c.Name != now.Name || c.Realm != now.Realm)];
    }

    public HudView View()
    {
        lock (_lock)
        {
            if (!_gameRunning) return new HudView(HudStatus.NotRunning, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
            if (_character is null) return new HudView(HudStatus.Waiting, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
            var age = clock.GetUtcNow() - _lastFresh;
            return new HudView(age > StaleAfter ? HudStatus.Stale : HudStatus.Live, age.TotalSeconds, _character, _tracker?.Rates(), _vitals, Quests(), _trainer?.Spells, _professions, _materials, _recipes, _run, _kills, _step, _cooldowns, _window);
        }
    }

    private QuestLogView? Quests()
    {
        if (_questList is null) return null;
        if (_questList.Ids is null) return new QuestLogView(0, null);
        var known = new List<QuestSnapshot>();
        foreach (var id in _questList.Ids)
        {
            if (_quests.TryGetValue(id, out var quest)) known.Add(quest);
        }
        return new QuestLogView(_questList.Ids.Count, known);
    }

    public DecodeStats Stats()
    {
        lock (_lock)
            return new DecodeStats(_captures, _accepted, _repeats, new Dictionary<Reject, long>(_rejected), _sequence, _lastResult);
    }
}
