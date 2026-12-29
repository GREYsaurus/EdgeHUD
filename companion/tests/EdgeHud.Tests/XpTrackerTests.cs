using EdgeHud.Core;

namespace EdgeHud.Tests;

public class XpTrackerTests
{
    private readonly XpTracker _tracker = new();
    private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private void See(int? level, long? xp, long? max) => _tracker.Add(new() { Level = level, Xp = xp, XpMax = max }, _now);

    /// <summary>Plays with steady snapshots, gaining the same amount every ten seconds.</summary>
    private void Play(double minutes, int level, ref long xp, long max, long perTick)
    {
        for (var t = 0; t < minutes * 6; t++)
        {
            _now += TimeSpan.FromSeconds(10);
            xp += perTick;
            See(level, xp, max);
        }
    }

    [Fact]
    public void Steady_play_gives_the_expected_rates()
    {
        long xp = 0;
        See(10, xp, 100_000);
        Play(30, 10, ref xp, 100_000, 100);
        var rates = _tracker.Rates();
        Assert.Equal(18_000, rates.SessionXp);
        Assert.Equal(36_000, rates.SessionPerHour!.Value, 1);
        Assert.Equal(36_000, rates.RecentPerHour!.Value, 1);
        Assert.Equal(82_000 / 36_000d, rates.TimeToLevel!.Value.TotalHours, 3);
    }

    [Fact]
    public void Recent_rate_forgets_what_is_older_than_fifteen_minutes()
    {
        long xp = 0;
        See(10, xp, 100_000);
        Play(30, 10, ref xp, 100_000, 100);
        Play(15, 10, ref xp, 100_000, 0);
        var rates = _tracker.Rates();
        Assert.Equal(0, rates.RecentPerHour);
        Assert.Equal(24_000, rates.SessionPerHour!.Value, 1);
        Assert.NotNull(rates.TimeToLevel); // falls back to the session's pace
    }

    [Fact]
    public void No_rate_is_shown_in_the_first_minute()
    {
        long xp = 0;
        See(10, xp, 1_000);
        Play(0.5, 10, ref xp, 1_000, 10);
        Assert.Null(_tracker.Rates().SessionPerHour);
        Assert.Null(_tracker.Rates().TimeToLevel);
        Assert.Equal(30, _tracker.Rates().SessionXp);
    }

    [Fact]
    public void No_gain_means_no_time_to_level()
    {
        long xp = 50;
        See(10, xp, 1_000);
        Play(5, 10, ref xp, 1_000, 0);
        Assert.Equal(0, _tracker.Rates().SessionPerHour);
        Assert.Null(_tracker.Rates().TimeToLevel);
    }

    [Theory]
    [InlineData(new int[] { 11, 40, 1200 })]                  // all at once
    [InlineData(new int[] { 10, 40, 1200, 11, 40, 1200 })]    // level late
    [InlineData(new int[] { 11, 900, 1000, 11, 40, 1200 })]   // level early
    [InlineData(new int[] { 11, 40, 1000, 11, 40, 1200 })]   // new amount late
    public void Level_up_counts_the_xp_once(int[] steps)
    {
        See(10, 900, 1000);
        for (var i = 0; i < steps.Length; i += 3)
        {
            _now += TimeSpan.FromSeconds(1);
            See(steps[i], steps[i + 1], steps[i + 2]);
        }
        Assert.Equal(140, _tracker.Rates().SessionXp);
    }

    [Fact]
    public void Reload_and_game_restart_keep_the_session()
    {
        long xp = 0;
        See(10, xp, 100_000);
        Play(10, 10, ref xp, 100_000, 100);
        _now += TimeSpan.FromMinutes(20); // closed; the gap isn't play time
        See(10, xp, 100_000);
        Assert.Equal(36_000, _tracker.Rates().SessionPerHour!.Value, 1);
    }

    [Fact]
    public void Half_an_hour_away_starts_a_new_session()
    {
        long xp = 0;
        See(10, xp, 100_000);
        Play(10, 10, ref xp, 100_000, 100);
        _now += TimeSpan.FromMinutes(31);
        See(10, xp, 100_000);
        Assert.Equal(0, _tracker.Rates().SessionXp);
        Assert.Null(_tracker.Rates().SessionPerHour);
    }

    [Fact]
    public void Xp_gained_while_unreadable_counts_with_its_time()
    {
        See(10, 0, 100_000);
        _now += TimeSpan.FromMinutes(6);
        See(10, 1_000, 100_000);
        Assert.Equal(10_000, _tracker.Rates().SessionPerHour!.Value, 1);
    }

    [Fact]
    public void Hidden_values_and_the_level_cap_add_nothing()
    {
        See(59, 100, 1_000);
        _now += TimeSpan.FromSeconds(10);
        See(null, null, null);
        _now += TimeSpan.FromSeconds(10);
        See(59, 150, 1_000);
        Assert.Equal(50, _tracker.Rates().SessionXp);
        See(60, 0, 0);
        Assert.Equal(50, _tracker.Rates().SessionXp);
        Assert.Null(_tracker.Rates().TimeToLevel);
    }
}
