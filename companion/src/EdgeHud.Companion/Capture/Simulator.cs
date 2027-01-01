using EdgeHud.Core;

namespace EdgeHud.Companion.Capture;

// Plays a made-up character and draws a real strip, so everything after the screen capture runs
// exactly as it does with the game
public sealed class Simulator(TimeProvider clock) : IStripSource
{
    public static readonly string[] Actions =
        ["levelUp", "reload", "switchCharacter", "freeze", "cover", "corrupt", "closeGame", "hideValues", "levelCap", "lowSupplies", "manyQuests", "noQuests", "skillUp", "enterDungeon", "pull", "killBoss", "leaveDungeon", "guideStep", "useCooldowns", "openProfession", "openTrainer", "closeWindow", "resume"];

    private const int LevelCap = 60;
    private const int ImageWidth = Protocol.StripWidth + 40, ImageHeight = Protocol.StripHeight + 16, X = 20, Y = 8;

    private static readonly (string Zone, string Subzone)[] Places =
        [("Duskwood", "Raven Hill"), ("Duskwood", ""), ("Stranglethorn Vale", "Nesingwary's Expedition"), ("Wetlands", "Menethil Harbor")];

    private static readonly TrainerSpell[] Spells =
        [new("Hunter's Mark", 2, 22), new("Serpent Sting", 3, 18), new("Aimed Shot", null, 20), new("Disengage", null, 20)];

    private readonly Lock _lock = new();
    private readonly Random _random = new();
    private readonly CharacterSnapshot[] _characters =
    [
        new() { Name = "Thornwick", Realm = "Simulated", Class = "HUNTER", Level = 23, Xp = 9_800, XpMax = 27_400, Rested = 11_000, Zone = "Duskwood", Subzone = "Raven Hill", LevelCap = LevelCap },
        new() { Name = "Brindlemoor", Realm = "Simulated", Class = "PALADIN", Level = 7, Xp = 900, XpMax = 4_500, Rested = 0, Zone = "Westfall", Subzone = "Sentinel Hill", LevelCap = LevelCap },
    ];

    private readonly StatusSnapshot[] _status =
    [
        new() { Owner = "Thornwick", Money = 48_231, FreeSlots = 11, TotalSlots = 52, LowestDurability = 78, BrokenItems = 0, TalentPoints = 0, TrainerVisited = true, TrainerReady = 0, TrainerNextLevel = 24 },
        new() { Owner = "Brindlemoor", Money = 912, FreeSlots = 5, TotalSlots = 28, LowestDurability = 94, BrokenItems = 0, TalentPoints = 0, TrainerVisited = false },
    ];
    private readonly List<Profession>[] _professions =
    [
        [new(393, "Skinning", 141, 150), new(165, "Leatherworking", 96, 150), new(129, "First Aid", 62, 75), new(356, "Fishing", 1, 75), new(185, "Cooking", 75, 75)],
        [new(186, "Mining", 38, 75)],
    ];
    private static readonly OwnedItem[] Items =
        [new(2318, 21, 40), new(2320, 14, 0), new(2319, 12, 60), new(2589, 9, 0), new(6289, 0, 4), new(6308, 130, 0)];
    // Fine Leather Belt and everything after it are still to be learned.
    private static readonly long[] Recipes = [2881, 2152, 3816, 3756, 7751, 7753, 3275, 3276, 3277, 2963, 2385, 2660, 3320];
    private readonly List<QuestSnapshot>[] _quests = [Log(6), Log(2)];

    // Scarlet Monastery has wings, the Deadmines have a boss without an encounter.
    private static readonly RunSnapshot[] Dungeons = [new() { Instance = 36, Name = "The Deadmines", Map = 291 }, new() { Instance = 189, Name = "Scarlet Monastery", Map = 303 }];
    private static readonly Kill[][] Bosses =
        [[new(2741, 0), new(2742, 0), new(DungeonRun.NameSum("Sneed's Shredder"), 0), new(2743, 0), new(2745, 0), new(2744, 0), new(2747, 0)], [new(446, 0), new(447, 0)]];
    private static readonly StepSnapshot[] Steps =
    [
        new(null, "11-20 Example", [new(114, null, false, [new("Talk to Sven", false, true), new("Turn in Deliveries to Sven", true, false), new("Accept Worgen in the Woods", false, false), new("Kill Nightbane Shadow Weavers on the way to the cemetery and stay out of the crypt\nNightbane Shadow Weaver slain: 2/6", false, false)]),
            new(98, null, true, [new("Collect 7 Skeleton Fingers from anything you pass", false, true)])]),
        new(null, null, []),
    ];
    private readonly CooldownsSnapshot[] _cooldowns =
        [new("Thornwick", "Darkshire", 0, [new(15846, "Salt Shaker", 0)]), new("Brindlemoor", "Sentinel Hill", 0, [])];
    private WindowSnapshot _window = new(null, OpenWindow.None, null);
    private int _guideStep = 1;
    private int _dungeon = -1;
    private RunSnapshot? _run;
    private readonly List<Kill> _kills = [];

    private int _active;
    private string? _condition;
    private DateTimeOffset _conditionEnds = DateTimeOffset.MaxValue, _nextGain, _nextPaint, _nextPlace;
    private byte _sequence, _messageId;
    private byte[]? _painted;
    private readonly Queue<Frame> _pages = new();
    private int _refresh;

    public void Do(string action)
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            ref var c = ref _characters[_active];
            _condition = null;
            _conditionEnds = DateTimeOffset.MaxValue;
            switch (action)
            {
                case "levelUp" when c.XpMax > 0: Gain(ref c, c.XpMax!.Value - c.Xp!.Value + 120); break;
                case "switchCharacter": _active = 1 - _active; goto case "reload";
                case "reload":
                    _condition = "reload";
                    _conditionEnds = now.AddSeconds(4);
                    _sequence = (byte)_random.Next(256);
                    break;
                case "freeze" or "cover" or "corrupt" or "closeGame" or "hideValues": _condition = action; break;
                case "lowSupplies":
                    _status[_active] = _status[_active] with { FreeSlots = 1, LowestDurability = 0, BrokenItems = 2, TalentPoints = 3, TrainerVisited = true, TrainerReady = 4 };
                    break;
                case "manyQuests": _quests[_active] = Log(20); break;
                case "noQuests": _quests[_active] = []; break;
                case "skillUp":
                    var all = _professions[_active];
                    for (var i = 0; i < all.Count; i++) all[i] = all[i] with { Skill = Math.Min(300, all[i].Skill + 10), Maximum = Math.Max(all[i].Maximum, Math.Min(300, (all[i].Skill + 84) / 75 * 75)) };
                    break;
                case "enterDungeon":
                    _dungeon = (_dungeon + 1) % Dungeons.Length;
                    _run = Dungeons[_dungeon] with { Xp = 0, Money = 0 };
                    _kills.Clear();
                    // Quests of the Deadmines and the Library.
                    _quests[_active] = [.. Log(6).Zip(new uint[] { 214, 166, 168, 1049, 1050, 107 }, (q, id) => q with { Id = id })];
                    break;
                case "pull" when _run is not null: Pull(now); break;
                case "killBoss" when _run is not null && _kills.Count < Bosses[_dungeon].Length:
                    Pull(now);
                    _kills.Add(Bosses[_dungeon][_kills.Count] with { After = (int)(now.ToUnixTimeSeconds() - _run.Started!.Value) });
                    break;
                case "useCooldowns":
                    var ready = now.ToUnixTimeSeconds();
                    _cooldowns[_active] = _cooldowns[_active] with
                    {
                        Hearthstone = ready + 3_600,
                        Crafts = [new(17187, "Transmutes", ready + 169_200), new(11479, "Transmute: Iron to Gold", ready + 65), new(18560, "Mooncloth", ready + 342_000), new(15846, "Salt Shaker", null)],
                    };
                    break;
                case "openProfession":
                    // The next one each time, like switching inside the window
                    var learned = _professions[_active];
                    var next = (learned.FindIndex(p => p.Id == _window.Profession) + 1) % learned.Count;
                    _window = new(null, OpenWindow.Profession, learned[next].Id);
                    break;
                case "openTrainer": _window = new(null, OpenWindow.Trainer, null); break;
                case "closeWindow": _window = new(null, OpenWindow.None, null); break;
                case "guideStep": _guideStep = 1 - _guideStep; break;
                case "leaveDungeon": _run = null; break;
                case "levelCap": c = c with { Level = LevelCap, Xp = 0, XpMax = 0, Rested = 0 }; break;
            }
            _nextPaint = now;
            _refresh = 0;
        }
    }

    // Characters from earlier, for the list
    public static IEnumerable<KnownCharacter> Others(DateTimeOffset now)
    {
        var at = now.ToUnixTimeSeconds();
        return
        [
            new() { Name = "Emberwyn", Realm = "Simulated", Class = "MAGE", Level = 60, LevelCap = LevelCap, XpMax = 0, Rested = 0, Money = 3_120_455, Home = "Ironforge", Hearthstone = at - 100_000, LastSeen = at - 93_000,
                Professions = [new(197, "Tailoring", 300, 300), new(171, "Alchemy", 285, 300), new(185, "Cooking", 150, 225), new(129, "First Aid", 300, 300)],
                Crafts = [new(17187, "Transmutes", at - 50), new(18560, "Mooncloth", at + 200_000)] },
            new() { Name = "Oldbarrel", Realm = "Simulated", Class = "WARRIOR", Level = 11, LevelCap = LevelCap, XpMax = 8_800, Rested = 13_200, Money = 77, LastSeen = at - 3_000_000, Professions = [], Crafts = [] },
        ];
    }

    private void Pull(DateTimeOffset now) => _run = _run! with { Started = _run.Started ?? now.ToUnixTimeSeconds() };

    public CaptureResult Capture()
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            if (now >= _conditionEnds)
            {
                _condition = null;
                _conditionEnds = DateTimeOffset.MaxValue;
            }
            if (_condition == "closeGame") return new CaptureResult(false, null, 0, 0, "Simulator: game closed");

            Step(now);
            var image = new PixelImage(ImageWidth, ImageHeight);
            for (var i = 0; i < image.Bgra.Length; i++) image.Bgra[i] = (byte)(i % 4 == 3 ? 255 : 40);
            if (_condition is not ("reload" or "cover") && _painted is not null)
            {
                var bytes = _painted;
                if (_condition == "corrupt")
                {
                    bytes = (byte[])bytes.Clone();
                    bytes[_random.Next(Protocol.HeaderBytes, 60)] ^= 0x10;
                }
                StripRenderer.Draw(image, X, Y, bytes);
            }
            return new CaptureResult(true, image, X, Y, $"Simulator{(_condition is null ? "" : $": {_condition}")}");
        }
    }

    private void Step(DateTimeOffset now)
    {
        if (_condition is "freeze" or "reload") return;
        ref var c = ref _characters[_active];
        if (now >= _nextGain)
        {
            if (_nextGain != default && c.XpMax > 0) Kill(ref c);
            _nextGain = now.AddSeconds(_random.Next(4, 14));
            _nextPaint = now;
        }
        if (now >= _nextPlace)
        {
            if (_nextPlace != default)
            {
                var (zone, subzone) = Places[_random.Next(Places.Length)];
                c = c with { Zone = zone, Subzone = subzone };
            }
            _nextPlace = now.AddSeconds(45);
        }
        if (_pages.Count == 0 && now >= _nextPaint)
        {
            var hidden = _condition == "hideValues";
            Send(Protocol.CharacterMessage, Protocol.EncodeCharacter(hidden ? new CharacterSnapshot { Level = c.Level, LevelCap = LevelCap } : c));
            // Everything once, then only the odd refresh, like the addon.
            if (_refresh++ % 5 == 0)
            {
                var quests = _quests[_active];
                Send(Protocol.StatusMessage, Protocol.EncodeStatus(hidden ? new StatusSnapshot() : _status[_active]));
                Send(Protocol.WindowMessage, Protocol.EncodeWindow(_window with { Owner = hidden ? null : c.Name }));
                var run = new RunSnapshot();
                if (!hidden) run = (_run ?? run) with { Owner = c.Name };
                Send(Protocol.RunMessage, Protocol.EncodeRun(run));
                Send(Protocol.StepMessage, Protocol.EncodeStep(hidden ? new(null, null, []) : Steps[_guideStep] with { Owner = c.Name }));
                Send(Protocol.CooldownsMessage, Protocol.EncodeCooldowns(hidden ? new(null, null, null, null) : _cooldowns[_active]));
                // Everything with a small number is an encounter.
                Send(Protocol.KillsMessage, Protocol.EncodeKills(new(hidden ? null : c.Name, _run?.Instance, _run?.Started, [.. _kills.Where(k => k.Id < 10_000)], [.. _kills.Where(k => k.Id >= 10_000)])));
                if (!hidden && _status[_active] is { TrainerVisited: true, TrainerReady: var ready })
                    Send(Protocol.TrainerMessage, Protocol.EncodeTrainer(new(c.Name, [.. Spells.Take(ready ?? 0)])));
                Send(Protocol.ProfessionsMessage, Protocol.EncodeProfessions(hidden ? new ProfessionsSnapshot(null, null) : new ProfessionsSnapshot(c.Name, _professions[_active])));
                Send(Protocol.QuestListMessage, Protocol.EncodeQuestList(hidden ? new QuestListSnapshot(null, null) : new QuestListSnapshot(c.Name, [.. quests.Select(q => q.Id)])));
                Send(Protocol.MaterialsMessage, Protocol.EncodeMaterials(hidden ? new MaterialsSnapshot(null, null) : new MaterialsSnapshot(c.Name, Items)));
                Send(Protocol.RecipesMessage, Protocol.EncodeRecipes(hidden ? new RecipesSnapshot(null, null, null) : new RecipesSnapshot(c.Name, "Horde", Recipes)));
                if (!hidden) foreach (var quest in quests) Send(Protocol.QuestMessage, Protocol.EncodeQuest(quest));
            }
            _nextPaint = now.AddSeconds(2);
        }
        if (_pages.TryDequeue(out var frame)) _painted = Protocol.EncodeFrame(frame with { Sequence = ++_sequence });
    }

    private void Send(byte type, byte[] payload)
    {
        foreach (var page in Protocol.Paginate(payload, type, ++_messageId, 0)) _pages.Enqueue(page);
    }

    private void Kill(ref CharacterSnapshot c)
    {
        var (xp, money) = (_random.Next(120, 260), _random.Next(20, 140));
        Gain(ref c, xp);
        var status = _status[_active];
        _status[_active] = status with { Money = status.Money + money };
        if (_run?.Started is not null) _run = _run with { Xp = _run.Xp + xp, Money = _run.Money + money };
        var quests = _quests[_active];
        var i = quests.FindIndex(q => !q.Ready && !q.Failed && q.Objectives.Any(o => !o.Finished));
        if (i >= 0)
        {
            var objectives = quests[i].Objectives.ToList();
            var j = objectives.FindIndex(o => !o.Finished);
            objectives[j] = Objective(objectives[j].Text.Split(' ', 2)[1], objectives[j].Done + 1, objectives[j].Needed);
            quests[i] = quests[i] with { Objectives = objectives, Ready = objectives.All(o => o.Finished) };
        }
        _refresh = 0;
    }

    private static QuestObjective Objective(string what, int done, int needed) => new($"{done}/{needed} {what}", done, needed, done >= needed);

    private static List<QuestSnapshot> Log(int count)
    {
        QuestSnapshot[] samples =
        [
            new() { Title = "The Night Watch", Level = 24, Xp = 2050, Objectives = [Objective("Skeletal Fiend slain", 8, 15), Objective("Skeletal Horror slain", 3, 15)] },
            new() { Title = "Worgen in the Woods", Level = 23, Xp = 3900, Ready = true, Objectives = [Objective("Nightbane Shadow Weaver slain", 6, 6)] },
            new() { Title = "Raven Hill", Level = 22, Xp = 850 },
            new() { Title = "Gather Rot Blossoms for the Embalmer's Exceptionally Long Recipe", Level = 26, Xp = 1750, Objectives = [Objective("Rot Blossom", 2, 8), Objective("Vial of Spider Venom", 0, 5), Objective("Zombie Juice", 1, 1), Objective("Gooey Spider Leg", 4, 6), Objective("Skeleton Finger", 7, 10), Objective("Ghoul Fang", 0, 7)] },
            new() { Title = "The Missing Diplomat", Level = 28, Xp = 2300, Failed = true, Objectives = [Objective("Escort Bridges to safety", 0, 1)] },
            new() { Title = "Deliveries to Sven", Level = 21, Xp = 1600, Ready = true },
        ];
        return [.. Enumerable.Range(0, count).Select(i => samples[i % samples.Length] with { Id = (uint)(100 + i) })];
    }

    private static void Gain(ref CharacterSnapshot c, long amount)
    {
        var bonus = Math.Min(amount, c.Rested ?? 0) / 2;
        c = c with { Rested = c.Rested - bonus, Xp = c.Xp + amount };
        while (c.XpMax > 0 && c.Xp >= c.XpMax)
        {
            var capped = c.Level + 1 >= LevelCap;
            c = c with { Level = c.Level + 1, Xp = capped ? 0 : c.Xp - c.XpMax, XpMax = capped ? 0 : c.XpMax * 107 / 100 };
        }
    }

    public void Dispose() { }
}
