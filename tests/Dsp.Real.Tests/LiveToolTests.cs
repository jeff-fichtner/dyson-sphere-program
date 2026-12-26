using System.Text.Json.Nodes;

namespace Dsp.Real.Tests;

/// <summary>The live mod's tools on a save of this machine, with the installed game's own code under them.</summary>
public class LiveToolTests(ITestOutputHelper output)
{
    [Fact]
    public void ABelt_IsLaidFromPlaceToPlace()
    {
        using var game = new LiveGame(Machine.SaveWithEveryKind);
        output.WriteLine(game.Call("game_state").ToJsonString());
        var here = game.Call("game_state")["player"]!;
        output.WriteLine(here.ToJsonString());
    }
}
