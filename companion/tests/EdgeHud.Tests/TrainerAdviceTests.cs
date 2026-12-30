using EdgeHud.Core;

namespace EdgeHud.Tests;

public class TrainerAdviceTests
{
    private static ClassGuide Guide(params (int Level, string Buy)[] rows) => new(null, [.. rows.Select(r => new GuideTraining(r.Level, r.Buy, ""))], null);

    private static bool Wants(string buy, TrainerSpell spell, int rowLevel = 20, int level = 60) =>
        TrainerAdvice.For(Guide((4, "Jab, Kick"), (rowLevel, buy)), level, [spell])!.Spells!.Count == 1;

    [Theory]
    [InlineData("Fear 2", "Fear", 2, 20, true)]
    [InlineData("Fear 2", "Fear", 3, 20, false)]
    [InlineData("Fear 2", "Fear", null, 20, true)]
    [InlineData("Fear 2", "Fear", null, 8, false)]
    [InlineData("Fear", "Fear", null, 8, true)]
    [InlineData("Fear", "Fear", 1, 8, true)]
    [InlineData("Fear", "Fear", 2, 32, false)]
    [InlineData("Venom II", "Venom II", 2, 20, true)]
    [InlineData("Blink, Bolt 3–5 (for procs, later). Class quest: Imp", "Bolt", 4, 18, true)]
    [InlineData("Blink, Bolt 3–5 (for procs, later). Class quest: Imp", "Bolt", 6, 18, false)]
    [InlineData("Blink, Bolt 3–5 (for procs, later). Class quest: Imp", "Blink", null, 20, true)]
    [InlineData("Blink (Fear is better)", "Fear", null, 20, false)]
    [InlineData("Dark Word: Ache 2, Light", "Dark Word: Ache", 2, 20, true)]
    [InlineData("Totem quest: Fire (Hot Totem)", "Fire", null, 20, true)]
    [InlineData("Rend's new rank, Bash", "Rend", 2, 20, true)]
    [InlineData("Rend's new rank, Bash", "Rend", 3, 24, false)]
    [InlineData("Blink, two city teleports", "Teleport: Somewhere", null, 20, true)]
    [InlineData("Blink, two city teleports", "Portal: Somewhere", null, 20, false)]
    [InlineData("Venom, plus new ranks of anything you use", "Kick", 4, 20, true)]
    [InlineData("Venom, plus new ranks of anything you use", "Punt", 4, 20, false)]
    public void Reads_the_way_guides_are_written(string buy, string name, int? rank, int spellLevel, bool wanted) =>
        Assert.Equal(wanted, Wants(buy, new TrainerSpell(name, rank, spellLevel)));

    [Fact]
    public void Later_rows_wait_for_their_level()
    {
        var guide = Guide((8, "Fear"), (12, ""), (28, "Plague"));
        var advice = TrainerAdvice.For(guide, 20, [new("Fear", null, 8), new("Plague", 1, 20)])!;
        Assert.Equal("Fear", Assert.Single(advice.Spells!).Name);
        Assert.Equal(28, advice.NextLevel);
        Assert.Equal(28, TrainerAdvice.For(guide, 8, [])!.NextLevel);
        Assert.Null(TrainerAdvice.For(guide, 28, [])!.NextLevel);
    }

    [Fact]
    public void Without_a_guide_there_is_no_advice_and_without_a_list_no_count()
    {
        Assert.Null(TrainerAdvice.For(null, 20, []));
        Assert.Null(TrainerAdvice.For(Guide(), 20, []));
        Assert.Null(TrainerAdvice.For(Guide((8, "Fear")), null, []));
        Assert.Null(TrainerAdvice.For(Guide((8, "Fear")), 20, null)!.Spells);
    }

    [Fact]
    public void The_trainer_message_survives_encode_and_decode()
    {
        var spells = new TrainerSpell[] { new("Fear", 2, 32), new("Blink", null, 20) };
        var decoded = Protocol.DecodeTrainer(Protocol.EncodeTrainer(new("Alt", spells)))!;
        Assert.Equal("Alt", decoded.Owner);
        Assert.Equal(spells, decoded.Spells);
        Assert.Empty(Protocol.DecodeTrainer(Protocol.EncodeTrainer(new("Alt", [])))!.Spells);
        Assert.Null(Protocol.DecodeTrainer([2, 9, 1]));
    }
}
