using System.ComponentModel;
using System.Diagnostics;
using EdgeHud.Core;

namespace EdgeHud.Tests;

// Runs the real addon code in LuaJIT and decodes what it paints. Skipped without luajit on the PATH.
public class AddonTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "addon", "EdgeHUD"))) folder = folder.Parent;
        return folder?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found.");
    }

    private static (int ExitCode, string Output)? RunLua(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("luajit", $"addon/tests/run.lua {arguments}")
            {
                WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            })!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output + errors.Result);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    [Fact]
    public void The_addons_own_tests_pass()
    {
        if (RunLua("") is not { } result) return;
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public void The_companion_reads_what_the_addon_paints()
    {
        if (RunLua("export") is not { } result) return;
        Assert.True(result.ExitCode == 0, result.Output);

        var messages = new Dictionary<string, CharacterSnapshot>();
        var statuses = new Dictionary<string, StatusSnapshot>();
        var lists = new Dictionary<string, QuestListSnapshot>();
        var trainers = new Dictionary<string, TrainerSnapshot>();
        var professions = new Dictionary<string, ProfessionsSnapshot>();
        var materials = new Dictionary<string, MaterialsSnapshot>();
        var recipes = new Dictionary<string, RecipesSnapshot>();
        var runs = new Dictionary<string, RunSnapshot>();
        var steps = new Dictionary<string, StepSnapshot>();
        var cooldowns = new Dictionary<string, CooldownsSnapshot>();
        var windows = new Dictionary<string, WindowSnapshot>();
        var kills = new Dictionary<string, KillsSnapshot>();
        var quests = new Dictionary<uint, QuestSnapshot>();
        var assembler = new MessageAssembler();
        foreach (var line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (name, cells) = (line.Split(' ')[0], line.Split(' ')[1]);
            Assert.Equal(Protocol.Columns * Protocol.Rows, cells.Length);
            var image = new PixelImage(460, 30);
            for (var i = 0; i < cells.Length; i++)
                for (var pixel = 0; pixel < 9; pixel++)
                {
                    var x = 30 + i % Protocol.Columns * 3 + pixel % 3;
                    var o = ((8 + i / Protocol.Columns * 3 + pixel / 3) * image.Width + x) * 4;
                    var color = cells[i] - '0';
                    image.Bgra[o] = (byte)((color & 1) * 255);
                    image.Bgra[o + 1] = (byte)((color >> 1 & 1) * 255);
                    image.Bgra[o + 2] = (byte)((color >> 2 & 1) * 255);
                }
            Assert.Equal(Reject.None, new StripDecoder().Decode(image, 30, 8, out var frame));
            if (assembler.Add(frame!) is not { } payload) continue;
            switch (frame!.Type)
            {
                case Protocol.CharacterMessage: messages[name] = Protocol.DecodeCharacter(payload)!; break;
                case Protocol.StatusMessage: statuses[name] = Protocol.DecodeStatus(payload)!; break;
                case Protocol.QuestListMessage: lists[name] = Protocol.DecodeQuestList(payload)!; break;
                case Protocol.TrainerMessage: trainers[name] = Protocol.DecodeTrainer(payload)!; break;
                case Protocol.ProfessionsMessage: professions[name] = Protocol.DecodeProfessions(payload)!; break;
                case Protocol.MaterialsMessage: materials[name] = Protocol.DecodeMaterials(payload)!; break;
                case Protocol.RecipesMessage: recipes[name] = Protocol.DecodeRecipes(payload)!; break;
                case Protocol.RunMessage: runs[name] = Protocol.DecodeRun(payload)!; break;
                case Protocol.StepMessage: steps[name] = Protocol.DecodeStep(payload)!; break;
                case Protocol.CooldownsMessage: cooldowns[name] = Protocol.DecodeCooldowns(payload)!; break;
                case Protocol.WindowMessage: windows[name] = Protocol.DecodeWindow(payload)!; break;
                case Protocol.KillsMessage: kills[name] = Protocol.DecodeKills(payload)!; break;
                case Protocol.QuestMessage: var quest = Protocol.DecodeQuest(payload)!; quests[quest.Id] = quest; break;
                default: Assert.Fail($"Unknown message type {frame.Type}"); break;
            }
        }

        Assert.Equal(ProtocolTests.Sample, messages["sample"]);
        Assert.Equal(new CharacterSnapshot { Realm = "Testrealm", Level = 23, XpMax = 27_400, Subzone = "Raven Hill", LevelCap = 60 }, messages["hidden"]);
        var text = new string('é', 24);
        Assert.Equal(ProtocolTests.Sample with { Name = text, Realm = text, Zone = text, Subzone = text, Rested = 0 }, messages["long"]);

        Assert.Equal(new StatusSnapshot
        {
            Owner = "Thörnwick", Money = 123_456, FreeSlots = 9, TotalSlots = 44, LowestDurability = 0, BrokenItems = 1, TalentPoints = 2, TrainerVisited = false,
        }, statuses["sample"]);
        Assert.Equal(new StatusSnapshot { TrainerVisited = false }, statuses["hidden"]);

        Assert.False(trainers.ContainsKey("sample"));
        Assert.Equal("Thörnwick", trainers["trainer"].Owner);
        Assert.Equal([new TrainerSpell("Aimed Shot", 1, 20), new("Scatter Shot", null, 22), new("Serpent Sting", 3, 22)], trainers["trainer"].Spells);

        Assert.Equal("Thörnwick", professions["sample"].Owner);
        Assert.Equal([new Profession(393, "Skinning", 110, 150), new(356, "Fishing", 1, 75), new(185, "Köche", 75, 75)], professions["sample"].Known!);
        Assert.Null(professions["hidden"].Known);
        Assert.Empty(professions["long"].Known!);

        Assert.Equal("Thörnwick", materials["sample"].Owner);
        Assert.Equal([new OwnedItem(2318, 40, 20), new(2589, 0, 65535), new(4289, 3, 0)], materials["sample"].Known!);
        Assert.Null(materials["hidden"].Known);
        Assert.Empty(materials["long"].Known!);

        Assert.Equal(("Thörnwick", "Horde"), (recipes["sample"].Owner, recipes["sample"].Side));
        Assert.Equal([2331, 1297122], recipes["sample"].Known!);
        Assert.Equal((null, null), (recipes["hidden"].Side, recipes["hidden"].Known));
        Assert.Null(recipes["long"].Side);
        Assert.Empty(recipes["long"].Known!);

        Assert.Equal(new RunSnapshot { Owner = "Thörnwick" }, runs["sample"]);
        var run = runs["dungeon"];
        Assert.InRange(run.Started!.Value, 1_790_000_000, 1_790_001_000);
        Assert.Equal(new RunSnapshot { Owner = "Thörnwick", Instance = 36, Name = "The Deadmines", Map = 291, Started = run.Started, Xp = 210, Money = 55 }, run);
        Assert.Equal((run.Instance, run.Started), (kills["dungeon"].Instance, kills["dungeon"].Started));
        Assert.Equal(2741, Assert.Single(kills["dungeon"].Encounters).Id);
        Assert.InRange(kills["dungeon"].Encounters[0].After, 1, 3);
        Assert.Equal(DungeonRun.NameSum("Sneed's Shredder"), Assert.Single(kills["dungeon"].Names).Id);
        Assert.Null(runs["long"].Instance);

        Assert.Equal(("Thörnwick", "Darkshire", 0L), (cooldowns["sample"].Owner, cooldowns["sample"].Home, cooldowns["sample"].Hearthstone));
        Assert.Empty(cooldowns["sample"].Crafts!);
        Assert.Equal(["Transmutes", "Mooncloth", "Salt Shaker"], cooldowns["cooldowns"].Crafts!.Select(c => c.Name));
        Assert.Equal((0L, 0L), (cooldowns["cooldowns"].Crafts![1].Ready, cooldowns["cooldowns"].Crafts![2].Ready));
        Assert.InRange(cooldowns["cooldowns"].Crafts![0].Ready!.Value - cooldowns["cooldowns"].Hearthstone!.Value, 169_200 - 3_002, 169_200 - 2_998);
        Assert.Equal((null, null), (cooldowns["hidden"].Home, cooldowns["hidden"].Hearthstone));

        Assert.Equal(new WindowSnapshot("Thörnwick", OpenWindow.None, null), windows["sample"]);
        Assert.Equal(new WindowSnapshot("Thörnwick", OpenWindow.Trainer, null), windows["trainer"]);
        Assert.Equal(new WindowSnapshot("Thörnwick", OpenWindow.Profession, 393), windows["crafting"]);
        Assert.Equal(OpenWindow.None, windows["hidden"].Kind);

        Assert.Empty(steps["sample"].Steps);
        Assert.Equal(("Thörnwick", "06-10 Durotar", 2), (steps["step"].Owner, steps["step"].Guide, steps["step"].Steps.Count));
        Assert.Equal((114, false), (steps["step"].Steps[0].Index, steps["step"].Steps[0].Meanwhile));
        Assert.Equal([new StepLine("Talk to Gar'Thok", false, true), new("Accept Encroachment", true, false), new("Kill Razormane Quilboars\nQuilboar slain: 1/4", false, false)], steps["step"].Steps[0].Lines);
        Assert.Equal((3, true, new StepLine("Kill Boars as you go", false, true)), (steps["step"].Steps[1].Index, steps["step"].Steps[1].Meanwhile, Assert.Single(steps["step"].Steps[1].Lines)));
        Assert.Empty(steps["long"].Steps);

        Assert.Equal([56u, 57u, 58u, 59u], lists["sample"].Ids!);
        Assert.Null(lists["hidden"].Ids);
        Assert.Equal([90u], lists["long"].Ids!);

        Assert.Equal(("The Night Watch", 24, false, false), (quests[56].Title, quests[56].Level, quests[56].Ready, quests[56].Failed));
        Assert.Equal([new QuestObjective("8/15 Skeletal Fiend slain", 8, 15, false), new QuestObjective("3/15 Skeletal Horror slain", 3, 15, false)], quests[56].Objectives);
        Assert.Equal(("Wörgen in the Woods", true), (quests[57].Title, quests[57].Ready));
        Assert.Empty(quests[58].Objectives);
        Assert.Equal([1500L, 1350L, 90L, 2000L], new uint[] { 56, 57, 58, 59 }.Select(id => quests[id].Xp!.Value));
        Assert.Null(quests[90].Xp);
        Assert.True(quests[59].Failed);
        Assert.Equal(text, quests[90].Title);
        Assert.Equal(6, quests[90].Objectives.Count);
        Assert.Equal(new QuestObjective("6" + new string('é', 39), 6, 300, false), quests[90].Objectives[5]);
    }
}
