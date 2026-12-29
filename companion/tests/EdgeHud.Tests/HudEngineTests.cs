using EdgeHud.Core;

namespace EdgeHud.Tests;

public class HudEngineTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private readonly HudEngine _engine;
    private byte _sequence;

    public HudEngineTests()
    {
        _engine = new HudEngine(_clock);
        _engine.SetGameRunning(true);
    }

    private void Send(CharacterSnapshot s, double seconds = 2)
    {
        _clock.Now += TimeSpan.FromSeconds(seconds);
        Assert.Equal(Reject.None, _engine.Process(ProtocolTests.Draw(ProtocolTests.FrameFor(s, ++_sequence)), 30, 8));
    }

    [Fact]
    public void Goes_from_waiting_to_live_to_stale_to_not_running()
    {
        Assert.Equal(HudStatus.Waiting, _engine.View().Status);
        Send(ProtocolTests.Sample);
        Assert.Equal(HudStatus.Live, _engine.View().Status);

        // The same picture again and again is a frozen game, not fresh data.
        for (var i = 0; i < 7; i++)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            _engine.Process(ProtocolTests.Draw(ProtocolTests.FrameFor(ProtocolTests.Sample, _sequence)), 30, 8);
        }
        Assert.Equal(HudStatus.Stale, _engine.View().Status);

        _engine.SetGameRunning(false);
        Assert.Equal(HudStatus.NotRunning, _engine.View().Status);
        Assert.Null(_engine.View().Character);

        _engine.SetGameRunning(true);
        Assert.Equal(HudStatus.Waiting, _engine.View().Status);
    }

    [Fact]
    public void Bad_frames_change_nothing()
    {
        Send(ProtocolTests.Sample);
        var bad = ProtocolTests.FrameFor(ProtocolTests.Sample with { Level = 99 }, 77);
        bad[20] ^= 4;
        Assert.Equal(Reject.BadChecksum, _engine.Process(ProtocolTests.Draw(bad), 30, 8));
        Assert.Equal(23, _engine.View().Character!.Level);
        Assert.Equal(1, _engine.Stats().Rejected[Reject.BadChecksum]);
    }

    [Fact]
    public void Each_character_keeps_its_own_session()
    {
        var main = ProtocolTests.Sample;
        var alt = main with { Name = "Alt", Level = 3, Xp = 10, XpMax = 900 };
        Send(main);
        Send(main with { Xp = main.Xp + 500 });
        Send(alt);
        Assert.Equal(0, _engine.View().Rates!.SessionXp);
        Send(alt with { Xp = 60 });
        Assert.Equal(50, _engine.View().Rates!.SessionXp);
        Send(main with { Xp = main.Xp + 500 });
        Assert.Equal(500, _engine.View().Rates!.SessionXp);
    }

    [Fact]
    public void Reset_starts_from_the_current_xp()
    {
        Send(ProtocolTests.Sample);
        Send(ProtocolTests.Sample with { Xp = 13_000 });
        _engine.ResetSession();
        Assert.Equal(0, _engine.View().Rates!.SessionXp);
        Send(ProtocolTests.Sample with { Xp = 13_100 });
        Assert.Equal(100, _engine.View().Rates!.SessionXp);
    }

    [Fact]
    public void A_hidden_name_still_shows_the_rest()
    {
        Send(ProtocolTests.Sample with { Name = null });
        Assert.Equal(23, _engine.View().Character!.Level);
        Assert.Null(_engine.View().Rates);
    }
}
