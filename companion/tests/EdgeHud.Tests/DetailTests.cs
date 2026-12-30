using EdgeHud.Core;

namespace EdgeHud.Tests;

/// <summary>Status, quests and how the engine keeps them apart per character.</summary>
public class DetailTests
{
    internal static readonly StatusSnapshot Status = new()
    {
        Owner = "Thörnwick", Money = 123_456, FreeSlots = 9, TotalSlots = 44, LowestDurability = 40, BrokenItems = 1,
        TalentPoints = 2, TrainerVisited = true, TrainerReady = 3, TrainerNextLevel = 24,
    };

    private static QuestSnapshot Quest(uint id, int done = 1) => new()
    {
        Id = id, Title = $"Quest {id}", Level = 20, Objectives = [new($"{done}/5 Things", done, 5, done == 5), new("Speak to Sven", 0, 1, false)],
    };

    private readonly HudEngine _engine = new(TimeProvider.System);
    private byte _sequence, _message;

    public DetailTests() => _engine.SetGameRunning(true);

    private void Show(Frame frame) =>
        Assert.Equal(Reject.None, _engine.Process(ProtocolTests.Draw(Protocol.EncodeFrame(frame with { Sequence = ++_sequence })), 30, 8));

    private void Send(byte type, byte[] payload)
    {
        foreach (var page in Protocol.Paginate(payload, type, ++_message, 0)) Show(page);
    }

    private void Send(CharacterSnapshot c) => Send(Protocol.CharacterMessage, Protocol.EncodeCharacter(c));
    private void Send(StatusSnapshot s) => Send(Protocol.StatusMessage, Protocol.EncodeStatus(s));
    private void Send(QuestSnapshot q) => Send(Protocol.QuestMessage, Protocol.EncodeQuest(q));
    private void List(params uint[]? ids) => Send(Protocol.QuestListMessage, Protocol.EncodeQuestList(new("Thörnwick", ids)));

    private static void Same(QuestSnapshot expected, QuestSnapshot actual)
    {
        Assert.Equal(expected.Objectives, actual.Objectives);
        Assert.Equal(expected with { Objectives = actual.Objectives }, actual);
    }

    [Fact]
    public void Status_survives_encode_and_decode()
    {
        Assert.Equal(Status, Protocol.DecodeStatus(Protocol.EncodeStatus(Status)));
        Assert.Equal(new StatusSnapshot(), Protocol.DecodeStatus([]));
        Assert.Null(Protocol.DecodeStatus(Protocol.EncodeStatus(Status).AsSpan()[..^1]));
    }

    [Fact]
    public void Quests_survive_encode_and_decode()
    {
        foreach (var quest in new[] { Quest(4_000_000_000), Quest(7) with { Ready = true, Xp = 1350 }, Quest(8) with { Failed = true, Title = null, Level = null, Objectives = [] } })
            Same(quest, Protocol.DecodeQuest(Protocol.EncodeQuest(quest))!);
        Assert.Null(Protocol.DecodeQuest([]));
        Assert.Null(Protocol.DecodeQuest(Protocol.EncodeQuest(Quest(1)).AsSpan()[..^1]));
    }

    [Fact]
    public void An_unreadable_quest_log_is_not_an_empty_one()
    {
        Assert.Null(Protocol.DecodeQuestList(Protocol.EncodeQuestList(new("A", null)))!.Ids);
        Assert.Empty(Protocol.DecodeQuestList(Protocol.EncodeQuestList(new("A", [])))!.Ids!);

        Send(ProtocolTests.Sample);
        Assert.Null(_engine.View().Quests);
        List();
        Assert.Equal(0, _engine.View().Quests!.Total);
        Assert.NotNull(_engine.View().Quests!.Known);
        List(null);
        Assert.Null(_engine.View().Quests!.Known);
    }

    [Fact]
    public void The_list_decides_the_order_and_drops_finished_quests()
    {
        Send(ProtocolTests.Sample);
        List(3, 1, 2);
        Send(Quest(1));
        Send(Quest(3));
        Assert.Equal(3, _engine.View().Quests!.Total);
        Assert.Equal([3u, 1u], _engine.View().Quests!.Known!.Select(q => q.Id));
        Send(Quest(1, 5));
        Assert.True(_engine.View().Quests!.Known![1].Objectives[0].Finished);
        List(1);
        Assert.Equal([1u], _engine.View().Quests!.Known!.Select(q => q.Id));
    }

    [Fact]
    public void Ready_xp_counts_finished_quests_and_waits_until_all_are_known()
    {
        Send(ProtocolTests.Sample);
        List(1, 2, 3, 4);
        Send(Quest(1) with { Ready = true, Xp = 1000 });
        Send(Quest(2) with { Xp = 5000 });
        Send(Quest(3) with { Ready = true, Failed = true, Xp = 7000 });
        Assert.Null(_engine.View().Quests!.ReadyXp);
        Send(Quest(4) with { Ready = true, Xp = 250 });
        Assert.Equal(1250, _engine.View().Quests!.ReadyXp);
        Send(Quest(4) with { Ready = true });
        Assert.Null(_engine.View().Quests!.ReadyXp);
        Send(Quest(4));
        Assert.Equal(1000, _engine.View().Quests!.ReadyXp);
        List(2);
        Assert.Equal(0, _engine.View().Quests!.ReadyXp);
        List(null);
        Assert.Null(_engine.View().Quests!.ReadyXp);
    }

    [Fact]
    public void Materials_belong_to_one_character()
    {
        OwnedItem[] items = [new(4_000_000_000, 1, 65535), new(2589, 300, 0)];
        Send(ProtocolTests.Sample);
        Send(Protocol.MaterialsMessage, Protocol.EncodeMaterials(new("Someone", items)));
        Assert.Null(_engine.View().Materials);
        Send(Protocol.MaterialsMessage, Protocol.EncodeMaterials(new("Thörnwick", items)));
        Assert.Equal(items, _engine.View().Materials!.Known!);
        Send(ProtocolTests.Sample with { Name = "Alt" });
        Assert.Null(_engine.View().Materials);
    }

    [Fact]
    public void Recipes_belong_to_one_character()
    {
        Send(ProtocolTests.Sample);
        Send(Protocol.RecipesMessage, Protocol.EncodeRecipes(new("Someone", "Horde", [2331])));
        Assert.Null(_engine.View().Recipes);
        Send(Protocol.RecipesMessage, Protocol.EncodeRecipes(new("Thörnwick", "Alliance", [2331, 4_000_000_000])));
        Assert.Equal("Alliance", _engine.View().Recipes!.Side);
        Assert.Equal([2331, 4_000_000_000], _engine.View().Recipes!.Known!);
        Send(ProtocolTests.Sample with { Name = "Alt" });
        Assert.Null(_engine.View().Recipes);
    }

    [Fact]
    public void Professions_belong_to_one_character()
    {
        var mining = new Profession(186, "Mining", 300, 300);
        Send(ProtocolTests.Sample);
        Assert.Null(_engine.View().Professions);
        Send(Protocol.ProfessionsMessage, Protocol.EncodeProfessions(new("Someone", [mining])));
        Assert.Null(_engine.View().Professions);
        Send(Protocol.ProfessionsMessage, Protocol.EncodeProfessions(new("Thörnwick", [mining, new(129, "First Aid", 1, 75)])));
        Assert.Equal([mining, new Profession(129, "First Aid", 1, 75)], _engine.View().Professions!.Known!);
        Send(Protocol.ProfessionsMessage, Protocol.EncodeProfessions(new("Thörnwick", null)));
        Assert.Null(_engine.View().Professions!.Known);
        Send(ProtocolTests.Sample with { Name = "Alt" });
        Assert.Null(_engine.View().Professions);
    }

    [Fact]
    public void Xp_can_cut_in_between_the_pages_of_a_quest()
    {
        var quest = Quest(9) with { Objectives = [.. Enumerable.Range(0, 5).Select(i => new QuestObjective(new string((char)('a' + i), 80), i, 9, false))] };
        var pages = Protocol.Paginate(Protocol.EncodeQuest(quest), Protocol.QuestMessage, 200, 0);
        Assert.True(pages.Count > 2);
        Send(ProtocolTests.Sample);
        List(9);
        var longZone = ProtocolTests.Sample with { Zone = new string('z', 48), Subzone = new string('s', 48), Class = new string('c', 48) };
        Show(pages[0]);
        Send(longZone);
        foreach (var page in pages.Skip(1)) Show(page);
        Same(quest, Assert.Single(_engine.View().Quests!.Known!));
        Assert.Equal(longZone, _engine.View().Character);
    }

    [Fact]
    public void Another_character_starts_clean_and_ignores_the_first_ones_values()
    {
        Send(ProtocolTests.Sample);
        Send(Status);
        List(1);
        Send(Quest(1));
        Send(ProtocolTests.Sample with { Name = "Alt" });
        Assert.Null(_engine.View().Vitals);
        Assert.Null(_engine.View().Quests);
        Send(Status);
        Assert.Null(_engine.View().Vitals);
        Assert.Null(_engine.View().Rates!.SessionMoney);
        Send(Status with { Owner = "Alt" });
        Assert.NotNull(_engine.View().Vitals);
    }

    [Fact]
    public void Session_money_counts_from_the_first_value_or_the_last_reset()
    {
        Send(ProtocolTests.Sample);
        Send(Status with { Money = 1000 });
        Assert.Equal(0, _engine.View().Rates!.SessionMoney);
        Send(Status with { Money = 1500 });
        Assert.Equal(500, _engine.View().Rates!.SessionMoney);
        Send(Status with { Money = 400 });
        Assert.Equal(-600, _engine.View().Rates!.SessionMoney);
        _engine.ResetSession();
        Assert.Equal(0, _engine.View().Rates!.SessionMoney);
        Send(Status with { Money = null });
        Send(Status with { Money = 450 });
        Assert.Equal(50, _engine.View().Rates!.SessionMoney);
    }

    [Fact]
    public void Guide_steps_survive_encode_and_decode()
    {
        var step = new StepSnapshot("Thörnwick", "11-20", [new(300, "Title", false, [new("Do\nit", true, false), new("Info", false, true)]), new(2, null, true, [])]);
        var read = Protocol.DecodeStep(Protocol.EncodeStep(step))!;
        Assert.Equal((step.Owner, step.Guide, 2), (read.Owner, read.Guide, read.Steps.Count));
        Assert.Equal(step.Steps[0].Lines, read.Steps[0].Lines);
        Assert.Equal(step.Steps[0] with { Lines = [] }, read.Steps[0] with { Lines = [] });
        Assert.Equal((2, null, true), (read.Steps[1].Index, read.Steps[1].Title, read.Steps[1].Meanwhile));
        Assert.Null(Protocol.DecodeStep(Protocol.EncodeStep(step).AsSpan()[..^1]));
    }

    [Fact]
    public void Random_payloads_never_throw()
    {
        var random = new Random(7);
        for (var i = 0; i < 20_000; i++)
        {
            var bytes = new byte[random.Next(60)];
            random.NextBytes(bytes);
            for (var j = 1; j < bytes.Length; j += 6) bytes[j] = (byte)random.Next(6);
            Protocol.DecodeStatus(bytes);
            Protocol.DecodeQuest(bytes);
            Protocol.DecodeQuestList(bytes);
            Protocol.DecodeTrainer(bytes);
            Protocol.DecodeProfessions(bytes);
            Protocol.DecodeMaterials(bytes);
            Protocol.DecodeRecipes(bytes);
            Protocol.DecodeRun(bytes);
            Protocol.DecodeKills(bytes);
            Protocol.DecodeStep(bytes);
        }
    }
}
