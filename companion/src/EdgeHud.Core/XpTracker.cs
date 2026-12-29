namespace EdgeHud.Core;

/// <param name="SessionPerHour">Null until a minute of play has been seen.</param>
/// <param name="TimeToLevel">Null when there is no recent pace to base it on.</param>
/// <param name="SessionMoney">Copper gained or, when negative, spent. Null when the money is unknown.</param>
public sealed record XpRates(long SessionXp, TimeSpan SessionTime, double? SessionPerHour, double? RecentPerHour, TimeSpan? TimeToLevel, long? SessionMoney);

/// <summary>
/// XP per hour for one character. Time runs on a play clock that skips long gaps without XP,
/// so a closed game or a screen that could not be read doesn't drag the rate down.
/// </summary>
public sealed class XpTracker
{
    public static readonly TimeSpan RecentWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MinimumTime = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LongestIdleGap = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan SessionTimeout = TimeSpan.FromMinutes(30);

    private readonly Queue<(TimeSpan At, long Amount)> _gains = new();
    private DateTimeOffset? _lastSeen;
    private TimeSpan _played;
    private long _total;
    private (int Level, long Xp, long Max)? _last;
    private bool _awaitingNewMax;
    private long? _firstMoney, _money;

    public void Add(CharacterSnapshot s, DateTimeOffset now)
    {
        if (_lastSeen is { } seen && now - seen > SessionTimeout) Reset();

        long gained = 0;
        if (s is { Level: { } level, Xp: { } xp, XpMax: { } max })
        {
            if (max > 0)
            {
                if (_last is { } last) gained = Gain(last, level, xp, max);
                _last = (level, xp, max);
            }
            else _last = null; // level cap
        }

        if (_lastSeen is { } previous)
        {
            var gap = now - previous;
            if (gap > TimeSpan.Zero && (gap <= LongestIdleGap || gained > 0)) _played += gap;
        }
        _lastSeen = now;

        if (gained > 0)
        {
            _total += gained;
            _gains.Enqueue((_played, gained));
        }
        while (_gains.TryPeek(out var oldest) && oldest.At <= _played - RecentWindow) _gains.Dequeue();
    }

    /// <summary>
    /// The level, the XP and the XP needed can change one after another during a level-up. Every level
    /// needs a different amount, so a change in that amount marks the level-up. When the XP has already
    /// dropped before the new amount shows up, the level-up is counted then and not a second time.
    /// </summary>
    private long Gain((int Level, long Xp, long Max) last, int level, long xp, long max)
    {
        var newMax = max != last.Max;
        var alreadyCounted = newMax && _awaitingNewMax;
        if (newMax) _awaitingNewMax = false;
        if (alreadyCounted) return Math.Max(0, xp - last.Xp);
        if (max < last.Max) return 0;
        if (!newMax)
        {
            if (xp >= last.Xp) return xp - last.Xp;
            if (level <= last.Level) return 0;
            _awaitingNewMax = true;
        }
        return Math.Max(0, last.Max - last.Xp) + xp;
    }

    public void AddMoney(long copper)
    {
        _firstMoney ??= copper;
        _money = copper;
    }

    /// <summary>Starts the session over. The next snapshot is the new starting point.</summary>
    public void Reset()
    {
        _gains.Clear();
        _played = TimeSpan.Zero;
        _total = 0;
        _last = null;
        _awaitingNewMax = false;
        _lastSeen = null;
        _firstMoney = _money = null;
    }

    public XpRates Rates()
    {
        double? session = null, recent = null;
        if (_played >= MinimumTime)
        {
            session = _total / _played.TotalHours;
            var window = _played < RecentWindow ? _played : RecentWindow;
            recent = _gains.Sum(g => g.Amount) / window.TotalHours;
        }
        TimeSpan? toLevel = null;
        var pace = recent > 0 ? recent : session;
        if (_last is { } last && pace > 0 && last.Max > last.Xp)
            toLevel = TimeSpan.FromHours((last.Max - last.Xp) / pace.Value);
        return new XpRates(_total, _played, session, recent, toLevel, _money - _firstMoney);
    }
}
