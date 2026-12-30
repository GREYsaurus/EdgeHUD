using EdgeHud.Core;

namespace EdgeHud.Tests;

public class GuideBookTests
{
    [Fact]
    public void Finds_the_guide_for_a_class()
    {
        var book = GuideBook.Parse("""{ "ROGUE": { "talents": [{ "from": 5, "to": 6, "name": "Quick", "rank": "2/2", "laterFrom": 10, "laterTo": 11 }], "training": [{ "level": 4, "buy": "Kick", "skip": "" }] } }""");
        Assert.Equal(new GuideTalent(5, 6, "Quick", "2/2", 10, 11), Assert.Single(book.For("ROGUE")!.Talents!));
        Assert.Equal("Kick", Assert.Single(book.For("ROGUE")!.Training!).Buy);
        Assert.Null(book.For("ROGUE")!.Notes);
        Assert.Null(book.For("MAGE"));
        Assert.Null(book.For(null));
    }

    [Fact]
    public void A_missing_file_means_no_guides()
    {
        var book = GuideBook.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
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
            Assert.NotNull(GuideBook.Load(path).Problem);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
