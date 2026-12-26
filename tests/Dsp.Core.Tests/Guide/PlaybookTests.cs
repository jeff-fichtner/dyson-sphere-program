using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

public class PlaybookTests
{
    private static string Text => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "playbook.json"));

    [Fact]
    public void EveryNameIsTheGamesNameForItsNumber()
    {
        var play = Situation.Play;
        var book = Situation.Book;
        var items = play.Packs.Select(p => (p.Item, p.Name))
            .Concat(play.Basics.Select(b => (b.Item, b.Name)))
            .Concat(play.Buildings.Select(b => (b.Item, b.Name)))
            .Concat(play.Recipes.Select(r => (r.Item, r.Name)))
            .Concat(play.Power.Generators.Select(g => (g.Item, g.Name)))
            .Concat(play.Safety.Kinds.Select(k => (k.Item, k.Name)));
        Assert.All(items, i => Assert.Equal(book.Name(i.Item), i.Name));
        var techs = play.Path.Select(m => (m.Tech, m.Name)).Concat(play.Safety.Research.Select(r => (r.Tech, r.Name)));
        Assert.All(techs, t => Assert.Equal(book.Tech(t.Tech).Name, t.Name));
        Assert.All(play.Recipes, r => Assert.Equal(book.Recipes[r.Recipe].Name, r.RecipeName));
    }

    [Fact]
    public void ThePathEndsAtMissionCompletedAndNothingOnItWaitsForSomethingLater()
    {
        var path = Situation.Play.Path.Select(m => m.Tech).ToList();
        Assert.Equal(1508, path[^1]);
        for (var i = 0; i < path.Count; i++)
        {
            Assert.DoesNotContain(path.Skip(i + 1), later => Situation.Book.Tech(path[i]).Before.Contains(later));
        }
    }

    [Fact]
    public void AMissingValueStopsWithItsName()
    {
        var text = Text.Replace("\"sorter\": 2011,", "");
        var error = Assert.Throws<InvalidDataException>(() => Playbook.Parse(text, "playbook.json"));
        Assert.Contains("sorter", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnUnknownValueStopsWithItsName()
    {
        var text = Text.Replace("\"sorter\": 2011,", "\"sorter\": 2011, \"sorters\": 1,");
        var error = Assert.Throws<InvalidDataException>(() => Playbook.Parse(text, "playbook.json"));
        Assert.Contains("sorters", error.Message);
    }

    [Fact]
    public void AKindLeftOutOfTheOrderStops()
    {
        var text = Text.Replace("\"safety\", \"supply\"", "\"supply\"");
        var error = Assert.Throws<InvalidDataException>(() => Playbook.Parse(text, "playbook.json"));
        Assert.Contains("safety", error.Message);
    }
}
