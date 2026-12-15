using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;

namespace Dsp.Core.Tests.Live;

public class ObjectPathTests
{
    private readonly World _world = new();
    private readonly ObjectPath _paths;

    public ObjectPathTests()
    {
        _paths = new ObjectPath(name => name switch
        {
            "Game" => typeof(Game),
            "Kind" => typeof(Kind),
            "Deep.Space" => typeof(Game),
            _ => null,
        });
        Game.Current.Value = _world;
    }

    [Theory]
    [InlineData("Game.Main.grids[1].count", 5)]
    [InlineData("Game.Main.Name", "Iron")]
    [InlineData("Game.Main._secret", 42)]
    [InlineData("Game.Main.lookup[\"seven\"]", 7)]
    [InlineData("Deep.Space.Main.grids[1].count", 5)]
    [InlineData("Game.Main.Find(1).count", 5)]
    [InlineData("Game.Main.Label(Game.Main.Name, Kind.Big)", "Iron-Big")]
    [InlineData("Game.Main.Half(-5)", -2.5)]
    public void Get_FollowsMembersIndexesAndCalls(string path, object expected)
    {
        Assert.Equal(expected, _paths.Get(path));
    }

    [Fact]
    public void Set_InsideAStructInAnArray_ChangesTheArray()
    {
        Assert.Equal(9, _paths.Set("Game.Main.grids[1].count", 9));
        Assert.Equal(9, _world.grids[1].count);
        Assert.Equal(2.5f, _paths.Set("Game.Main.grids[0].at.y", 2.5));
        Assert.Equal(2.5f, _world.grids[0].at.y);
    }

    [Fact]
    public void Set_TakesEnumsByName_VectorsAsLists_AndObjectsByPath()
    {
        Assert.Equal(Kind.Big, _paths.Set("Game.Main.kind", "big"));
        _paths.Set("Game.Main.grids[0].at", new JArray(1, 2, 3));
        Assert.Equal(3f, _world.grids[0].at.z);
        _paths.Set("Game.Main.other", new JObject { ["path"] = "Game.Main" });
        Assert.Same(_world, _world.other);
        _paths.Set("Game.Main.grids[0]", new JObject { ["count"] = 8 });
        Assert.Equal(8, _world.grids[0].count);
    }

    [Fact]
    public void Call_PicksTheOverloadThatTakesTheArguments()
    {
        Assert.Equal("text:a", _paths.Call("Game.Main.Over", ["a"]));
        Assert.Equal("number:3", _paths.Call("Game.Main.Over", [3]));
        Assert.Equal("grid:5", _paths.Call("Game.Main.Over", [new JObject { ["path"] = "Game.Main.grids[1]" }]));
    }

    [Fact]
    public void Call_WithOutputs_GivesThemBesideWhatItReturned()
    {
        var answer = Assert.IsType<Dictionary<string, object?>>(_paths.Call("Game.Main.Split", [7]));
        Assert.Equal(1, answer["rest"]);
        Assert.Equal(3, answer["returned"]);
    }

    [Fact]
    public void Call_OnAStruct_KeepsWhatTheCallChanged()
    {
        _paths.Call("Game.Main.grids[1].Double", []);
        Assert.Equal(10, _world.grids[1].count);
    }

    [Theory]
    [InlineData("Game.Main.grid", "Close names: grids")]
    [InlineData("Game.Main.grids[9]", "outside 0 to 1")]
    [InlineData("Game.Main.other.Name", "null World")]
    [InlineData("Nowhere.x", "no type Nowhere.x")]
    [InlineData("Game.Main.Find(\"x\")", "Find(Int32 index)")]
    [InlineData("Game.Main.grids[1", "']' is missing")]
    [InlineData("Game.Main.Boom()", "out of iron")]
    public void Get_WrongPath_SaysWhatIsWrong(string path, string expected)
    {
        var problem = Assert.ThrowsAny<ToolException>(() => _paths.Get(path));
        Assert.Contains(expected, problem.Message);
    }

    [Fact]
    public void View_ShowsFieldsToADepth_AndCutsLongLists()
    {
        _world.other = _world;
        var view = Assert.IsType<Dictionary<string, object?>>(ObjectView.Of(_world, 2, 1));
        Assert.Equal("World", view["$type"]);
        Assert.Equal("Iron", view["Name"]);
        var grids = Assert.IsType<Dictionary<string, object?>>(view["grids"]);
        Assert.Equal(2, grids["$count"]);
        var shallow = Assert.IsType<Dictionary<string, object?>>(ObjectView.Of(_world, 1, 1));
        Assert.Equal("<World>", shallow["other"]);
    }

    [Fact]
    public void View_OfAnEngineObject_NamesItByItsOwnText()
    {
        var view = Assert.IsType<Dictionary<string, object?>>(ObjectView.Of(new UnityEngine.Collider(), 1, 1));
        Assert.Equal("Collider", view["$type"]);
        Assert.Equal("rock (Collider)", view["$text"]);
    }

    public enum Kind
    {
        Small,
        Big,
    }

    public struct Point(float x, float y, float z)
    {
        public float x = x;
        public float y = y;
        public float z = z;
    }

    public struct Grid
    {
        public int count;
        public Point at;

        public void Double()
        {
            count *= 2;
        }
    }

    /// <summary>The way in, as a game's own static entry point is; each test sees its own world.</summary>
    public static class Game
    {
        public static readonly AsyncLocal<World?> Current = new();

        public static World? Main => Current.Value;
    }

    public sealed class World
    {
        public Grid[] grids = [new Grid { count = 3 }, new Grid { count = 5 }];
        public Dictionary<string, int> lookup = new() { ["seven"] = 7 };
        public World? other;
        public Kind kind;
        private readonly int _secret = 42;

        public string Name { get; set; } = "Iron";

        public int Secret => _secret;

        public Grid Find(int index)
        {
            return grids[index];
        }

        public string Label(string name, Kind kind)
        {
            return $"{name}-{kind}";
        }

        public double Half(double value)
        {
            return value / 2;
        }

        public string Over(string text)
        {
            return $"text:{text}";
        }

        public string Over(int number)
        {
            return $"number:{number}";
        }

        public string Over(Grid grid)
        {
            return $"grid:{grid.count}";
        }

        public int Split(int value, out int rest)
        {
            rest = value % 2;
            return value / 2;
        }

        public void Boom()
        {
            throw new InvalidOperationException("out of iron");
        }
    }
}
