using EdgeHud.Core;

namespace EdgeHud.Tests;

public class RosterTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly CharacterSnapshot Main = ProtocolTests.Sample with { Name = "Main" }, Alt = ProtocolTests.Sample with { Name = "Alt", Level = 5 };

    private readonly Clock _clock = new();
    private readonly HudEngine _engine;
    private byte _sequence;

    public RosterTests()
    {
        _engine = new HudEngine(_clock);
        _engine.SetGameRunning(true);
    }

    private void Send(byte type, byte[] payload)
    {
        _clock.Now += TimeSpan.FromSeconds(1);
        foreach (var frame in Protocol.Paginate(payload, type, ++_sequence, 0))
            Assert.Equal(Reject.None, _engine.Process(ProtocolTests.Draw(Protocol.EncodeFrame(frame with { Sequence = ++_sequence })), 30, 8));
    }

    private void Send(CharacterSnapshot c) => Send(Protocol.CharacterMessage, Protocol.EncodeCharacter(c));
    private void Send(CooldownsSnapshot c) => Send(Protocol.CooldownsMessage, Protocol.EncodeCooldowns(c));

    [Fact]
    public void Cooldowns_survive_the_strip()
    {
        Send(Main);
        Send(new CooldownsSnapshot("Main", "Darkshire", 1_790_000_000, [new(18560, "Mooncloth", 0), new(17187, "Transmutes", null), new(15846, "Salt Shaker", 1_790_000_001)]));
        var seen = _engine.View().Cooldowns!;
        Assert.Equal(("Darkshire", 1_790_000_000L), (seen.Home, seen.Hearthstone));
        Assert.Equal([new Craft(18560, "Mooncloth", 0), new(17187, "Transmutes", null), new(15846, "Salt Shaker", 1_790_000_001)], seen.Crafts!);
        Assert.Null(Protocol.DecodeCooldowns([4, 9, 0]));
    }

    [Fact]
    public void The_open_window_follows_the_game_and_the_character()
    {
        Send(Main);
        Send(Protocol.WindowMessage, Protocol.EncodeWindow(new("Main", OpenWindow.Profession, 393)));
        Assert.Equal(new WindowSnapshot("Main", OpenWindow.Profession, 393), _engine.View().Window);
        Send(Protocol.WindowMessage, Protocol.EncodeWindow(new("Main", OpenWindow.None, null)));
        Assert.Equal(OpenWindow.None, _engine.View().Window!.Kind);
        Send(Protocol.WindowMessage, Protocol.EncodeWindow(new("Main", OpenWindow.Trainer, null)));
        Send(Alt);
        Assert.Null(_engine.View().Window);
        Assert.Equal(OpenWindow.None, Protocol.DecodeWindow([2, 1, 9])!.Kind); // from a newer addon
        Assert.Null(Protocol.DecodeWindow([2, 5, 0]));
    }

    [Fact]
    public void Another_character_leaves_the_first_one_as_it_was()
    {
        Send(Main);
        Send(Protocol.StatusMessage, Protocol.EncodeStatus(new StatusSnapshot { Owner = "Main", Money = 500 }));
        Send(new CooldownsSnapshot("Main", "Darkshire", 0, [new(18560, "Mooncloth", 99)]));
        Assert.Empty(_engine.OtherCharacters());
        var lastSeen = _clock.Now.ToUnixTimeSeconds();

        Send(Alt);
        Assert.Null(_engine.View().Cooldowns);
        Send(new CooldownsSnapshot("Main", "Late", 0, [])); // a frame that was still on its way
        var main = Assert.Single(_engine.OtherCharacters());
        Assert.Equal(("Main", 23, 500L, "Darkshire", lastSeen), (main.Name, main.Level, main.Money, main.Home, main.LastSeen));
        Assert.Equal([new Craft(18560, "Mooncloth", 99)], main.Crafts!);

        Send(Main);
        Assert.Equal("Alt", Assert.Single(_engine.OtherCharacters()).Name);
    }

    [Fact]
    public void Hidden_values_keep_what_was_known()
    {
        Send(Main);
        Send(Protocol.StatusMessage, Protocol.EncodeStatus(new StatusSnapshot { Owner = "Main", Money = 500 }));
        Send(Main with { Level = null, Rested = null });
        Send(Protocol.StatusMessage, Protocol.EncodeStatus(new StatusSnapshot { Owner = "Main" }));
        Send(Main with { Name = null });
        Send(Alt);
        var main = Assert.Single(_engine.OtherCharacters());
        Assert.Equal((23, 500L, Main.Rested), (main.Level, main.Money, main.Rested));
    }

    [Fact]
    public void The_same_name_on_another_realm_is_someone_else()
    {
        Send(Main);
        Send(Main with { Realm = "Elsewhere", Level = 2 });
        Assert.Equal(23, Assert.Single(_engine.OtherCharacters()).Level);
    }

    [Fact]
    public void Characters_can_be_loaded_and_forgotten()
    {
        _engine.LoadCharacters([new KnownCharacter { Name = "Old", Realm = "R", LastSeen = 1 }, new KnownCharacter { Name = "Newer", Realm = "R", LastSeen = 2 }]);
        Assert.Equal(["Newer-R", "Old-R"], _engine.OtherCharacters().Select(c => c.Key));
        _engine.ForgetCharacter("Newer-R");
        _engine.ForgetCharacter("Nobody-R");
        Assert.Equal("Old", Assert.Single(_engine.Characters()).Name);
    }
}
