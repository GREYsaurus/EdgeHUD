using EdgeHud.Core;

namespace EdgeHud.Tests;

public class GuideBookTests
{
    [Fact]
    public void Finds_the_guide_for_a_class()
    {
        var book = GuideBook<ClassGuide>.Parse("""{ "ROGUE": { "talents": [{ "from": 5, "to": 6, "name": "Quick", "rank": "2/2", "laterFrom": 10, "laterTo": 11 }], "training": [{ "level": 4, "buy": "Kick", "skip": "" }] } }""");
        Assert.Equal(new GuideTalent(5, 6, "Quick", "2/2", 10, 11), Assert.Single(book.For("ROGUE")!.Talents!));
        Assert.Equal("Kick", Assert.Single(book.For("ROGUE")!.Training!).Buy);
        Assert.Null(book.For("ROGUE")!.Notes);
        Assert.Null(book.For("MAGE"));
        Assert.Null(book.For(null));
    }

    [Fact]
    public void Reads_profession_guides()
    {
        var book = GuideBook<ProfessionGuide>.Parse("""{ "185": { "name": "Cooking", "ranks": [{ "name": "Journeyman", "cap": 75, "skill": 50, "level": 10, "how": "Trainer" }], "steps": [{ "from": 1, "to": 40, "name": "Soup", "crafts": 45, "materials": [{ "name": "Water", "count": 90 }], "source": "Trainer" }, { "from": 40, "to": 300, "name": "Fish", "where": "The sea" }] } }""");
        var guide = Assert.Single(book.All).Value;
        Assert.Equal(new ProfessionRank("Journeyman", 75, 50, 10, "Trainer"), Assert.Single(guide.Ranks!));
        Assert.Equal((45, new GuideMaterial("Water", 90)), (guide.Steps![0].Crafts, Assert.Single(guide.Steps[0].Materials!)));
        Assert.Equal((null, "The sea"), (guide.Steps[1].Crafts, guide.Steps[1].Where));
    }

    [Fact]
    public void Reads_where_to_learn_a_rank()
    {
        var book = GuideBook<ProfessionGuide>.Parse("""{ "185": { "ranks": [{ "name": "Expert", "cap": 150, "learnFrom": [{ "name": "Cook", "zone": "Town", "side": "Horde", "at": "12, 34" }, { "name": "Baker" }] }] } }""");
        var places = Assert.Single(book.For("185")!.Ranks!).LearnFrom!;
        Assert.Equal([new GuidePlace("Cook", "Town", "Horde", "12, 34"), new GuidePlace("Baker", null, null)], places);
    }

    [Fact]
    public void A_missing_file_means_no_guides()
    {
        var book = GuideBook<ClassGuide>.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
        Assert.Equal(0, book.Count);
        Assert.Null(book.Problem);
    }

    [Fact]
    public void A_damaged_file_is_reported_and_does_not_throw()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{ \"ROGUE\": ");
            Assert.NotNull(GuideBook<ClassGuide>.Load(path).Problem);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
