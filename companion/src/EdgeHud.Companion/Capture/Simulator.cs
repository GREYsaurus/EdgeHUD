using EdgeHud.Core;

namespace EdgeHud.Companion.Capture;

/// <summary>
/// Plays a made-up character and draws a real strip, so everything after the screen capture runs
/// exactly as it does with the game.
/// </summary>
public sealed class Simulator(TimeProvider clock) : IStripSource
{
    public static readonly string[] Actions =
        ["levelUp", "reload", "switchCharacter", "freeze", "cover", "corrupt", "closeGame", "hideValues", "levelCap", "resume"];

    private const int LevelCap = 60;
    private const int ImageWidth = Protocol.StripWidth + 40, ImageHeight = Protocol.StripHeight + 16, X = 20, Y = 8;

    private static readonly (string Zone, string Subzone)[] Places =
        [("Duskwood", "Raven Hill"), ("Duskwood", ""), ("Stranglethorn Vale", "Nesingwary's Expedition"), ("Wetlands", "Menethil Harbor")];

    private readonly Lock _lock = new();
    private readonly Random _random = new();
    private readonly CharacterSnapshot[] _characters =
    [
        new() { Name = "Thornwick", Realm = "Simulated", Class = "HUNTER", Level = 23, Xp = 9_800, XpMax = 27_400, Rested = 11_000, Zone = "Duskwood", Subzone = "Raven Hill", LevelCap = LevelCap },
        new() { Name = "Brindlemoor", Realm = "Simulated", Class = "PALADIN", Level = 7, Xp = 900, XpMax = 4_500, Rested = 0, Zone = "Westfall", Subzone = "Sentinel Hill", LevelCap = LevelCap },
    ];

    private int _active;
    private string? _condition;
    private DateTimeOffset _conditionEnds = DateTimeOffset.MaxValue, _nextGain, _nextPaint, _nextPlace;
    private byte _sequence, _messageId;
    private byte[]? _painted;
    private readonly Queue<Frame> _pages = new();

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
                case "levelCap": c = c with { Level = LevelCap, Xp = 0, XpMax = 0, Rested = 0 }; break;
            }
            _nextPaint = now;
        }
    }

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
            if (_nextGain != default && c.XpMax > 0) Gain(ref c, _random.Next(120, 260));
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
            var shown = _condition == "hideValues" ? new CharacterSnapshot { Level = c.Level, LevelCap = LevelCap } : c;
            foreach (var page in Protocol.Paginate(Protocol.EncodeCharacter(shown), Protocol.CharacterMessage, ++_messageId, 0))
                _pages.Enqueue(page);
            _nextPaint = now.AddSeconds(2);
        }
        if (_pages.TryDequeue(out var frame)) _painted = Protocol.EncodeFrame(frame with { Sequence = ++_sequence });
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
