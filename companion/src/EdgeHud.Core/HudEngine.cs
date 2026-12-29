namespace EdgeHud.Core;

public enum HudStatus
{
    /// <summary>The game window isn't there.</summary>
    NotRunning,
    /// <summary>The game is running but no readable strip has been seen yet.</summary>
    Waiting,
    Live,
    /// <summary>There was data, but the addon has stopped updating it.</summary>
    Stale,
}

public sealed record HudView(HudStatus Status, double? AgeSeconds, CharacterSnapshot? Character, XpRates? Rates);

public sealed record DecodeStats(long Captures, long Accepted, long Repeats, IReadOnlyDictionary<Reject, long> Rejected, byte? Sequence, Reject LastResult);

/// <summary>Everything between captured pixels and what the HUD shows. Safe to call from several threads.</summary>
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
            }
            _gameRunning = running;
        }
    }

    /// <summary>Feeds one captured image, with the strip expected at (x, y).</summary>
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
        if (message is not null && frame.Type == Protocol.CharacterMessage)
        {
            if (Protocol.DecodeCharacter(message) is not { } character) return Reject.BadPayload;
            var now = clock.GetUtcNow();
            _character = character;
            _tracker = null;
            if (character.Name is { Length: > 0 } name)
            {
                var key = $"{name}-{character.Realm}";
                if (!_trackers.TryGetValue(key, out _tracker)) _trackers[key] = _tracker = new XpTracker();
                _tracker.Add(character, now);
            }
        }
        _accepted++;
        _sequence = frame.Sequence;
        _lastFresh = clock.GetUtcNow();
        return Reject.None;
    }

    public void ResetSession()
    {
        lock (_lock)
        {
            _tracker?.Reset();
            if (_character is { } c) _tracker?.Add(c, _lastFresh);
        }
    }

    public HudView View()
    {
        lock (_lock)
        {
            if (!_gameRunning) return new HudView(HudStatus.NotRunning, null, null, null);
            if (_character is null) return new HudView(HudStatus.Waiting, null, null, null);
            var age = clock.GetUtcNow() - _lastFresh;
            return new HudView(age > StaleAfter ? HudStatus.Stale : HudStatus.Live, age.TotalSeconds, _character, _tracker?.Rates());
        }
    }

    public DecodeStats Stats()
    {
        lock (_lock)
            return new DecodeStats(_captures, _accepted, _repeats, new Dictionary<Reject, long>(_rejected), _sequence, _lastResult);
    }
}
