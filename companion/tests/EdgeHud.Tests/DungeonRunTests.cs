using EdgeHud.Core;

namespace EdgeHud.Tests;

public class DungeonRunTests
{
    private static readonly IReadOnlyDictionary<string, DungeonGuide> Guides = GuideBook<DungeonGuide>.Parse("""
        {
          "mines": { "name": "The Mines", "instance": 36, "maps": [], "quests": [214, 166], "map": { "width": 100, "height": 50 }, "entrance": { "x": 0.1, "y": 0.2 }, "bosses": [
            { "name": "First", "rare": false, "encounters": [1, 11], "x": 0.5, "y": 0.6 }, { "name": "Nürse", "rare": false, "encounters": [] },
            { "name": "Wanderer", "rare": true, "encounters": [3] }, { "name": "Envoy", "rare": false, "side": "Horde", "encounters": [4] }] },
          "north": { "name": "Abbey: North", "instance": 189, "maps": [302], "bosses": [{ "name": "Vishas", "encounters": [444] }] },
          "south": { "name": "Abbey: South", "instance": 189, "maps": [303], "bosses": [{ "name": "Loksey", "encounters": [446] }] }
        }
        """).All;

    private static readonly RunSnapshot Mines = new() { Owner = "A", Instance = 36, Name = "Mines", Started = 1000, Xp = 50, Money = 7 };

    private static KillsSnapshot Kills(RunSnapshot run, params Kill[] encounters) => new("A", run.Instance, run.Started, encounters, []);

    private static DungeonRun? For(RunSnapshot? run, KillsSnapshot? kills = null, string? side = "Alliance") => DungeonRun.For(Guides, run, kills, side);

    [Fact]
    public void Run_and_kills_survive_encode_and_decode()
    {
        foreach (var run in new[] { Mines with { Map = 291 }, new RunSnapshot { Owner = "A" }, new RunSnapshot() }) Assert.Equal(run, Protocol.DecodeRun(Protocol.EncodeRun(run)));
        Assert.Null(Protocol.DecodeRun(Protocol.EncodeRun(Mines).AsSpan()[..^1]));
        var kills = new KillsSnapshot("A", 36, 1000, [new(2741, 60), new(3676, 65_535)], [new(uint.MaxValue, 0)]);
        var read = Protocol.DecodeKills(Protocol.EncodeKills(kills))!;
        Assert.Equal(kills.Encounters, read.Encounters);
        Assert.Equal(kills.Names, read.Names);
        Assert.Equal(("A", 36L, 1000L), (read.Owner, read.Instance, read.Started));
    }

    [Fact]
    public void Another_characters_run_is_never_shown()
    {
        var engine = new HudEngine(TimeProvider.System);
        engine.SetGameRunning(true);
        byte sequence = 0;
        void Send(byte type, byte[] payload)
        {
            foreach (var page in Protocol.Paginate(payload, type, ++sequence, sequence))
                Assert.Equal(Reject.None, engine.Process(ProtocolTests.Draw(Protocol.EncodeFrame(page)), 30, 8));
        }
        Send(Protocol.CharacterMessage, Protocol.EncodeCharacter(new() { Name = "A", Realm = "R" }));
        Send(Protocol.RunMessage, Protocol.EncodeRun(Mines));
        Send(Protocol.KillsMessage, Protocol.EncodeKills(Kills(Mines, new Kill(1, 5))));
        Assert.Equal(Mines, engine.View().Run);
        Assert.Single(engine.View().Kills!.Encounters);
        Send(Protocol.CharacterMessage, Protocol.EncodeCharacter(new() { Name = "B", Realm = "R" }));
        Send(Protocol.RunMessage, Protocol.EncodeRun(Mines));
        Assert.Null(engine.View().Run);
        Assert.Null(engine.View().Kills);
    }

    [Fact]
    public void Outside_there_is_no_run()
    {
        Assert.Null(For(null));
        Assert.Null(For(new RunSnapshot { Owner = "A" }));
    }

    [Fact]
    public void Bosses_are_marked_by_encounter_or_by_name()
    {
        var kills = Kills(Mines, new Kill(11, 60)) with { Names = [new(DungeonRun.NameSum("Nürse"), 90), new(DungeonRun.NameSum("Miner"), 5)] };
        var wing = Assert.Single(For(Mines, kills)!.Wings);
        Assert.Equal([new DungeonBoss("First", false, 60, .5, .6), new("Nürse", false, 90, null, null), new("Wanderer", true, null, null, null)], wing.Bosses);
        Assert.Equal(90, wing.FinishedAfter); // without the rare one and the one only the Horde fights
        Assert.Null(Assert.Single(For(Mines, kills, "Horde")!.Wings).FinishedAfter);
        Assert.Equal(4, Assert.Single(For(Mines, kills, null)!.Wings).Bosses.Count);
        Assert.Equal([214, 166], wing.Quests);
    }

    [Fact]
    public void Kills_of_the_run_before_dont_count()
    {
        foreach (var old in new[] { Mines with { Started = 900 }, Mines with { Instance = 189 }, Mines with { Started = null } })
            Assert.All(Assert.Single(For(Mines, Kills(old, new Kill(1, 60)))!.Wings).Bosses, b => Assert.Null(b.KilledAfter));
    }

    [Fact]
    public void The_wing_comes_from_the_latest_kill_then_from_the_map()
    {
        var run = Mines with { Instance = 189 };
        Assert.Equal(["north", "south"], For(run)!.Wings.Select(w => w.Key));
        Assert.Null(For(run)!.Here);
        Assert.Equal("south", For(run with { Map = 303 })!.Here);
        Assert.Equal("north", For(run with { Map = 303 }, Kills(run, new Kill(444, 10)))!.Here);
        Assert.Equal("south", For(run, Kills(run, new Kill(444, 10), new Kill(446, 20)))!.Here);
    }

    [Fact]
    public void A_dungeon_without_a_guide_still_has_a_run()
    {
        var run = For(Mines with { Instance = 0, Name = null })!;
        Assert.Empty(run.Wings);
        Assert.Equal((1000L, 50L, 7L), (run.Started!.Value, run.Xp!.Value, run.Money!.Value));
    }
}
