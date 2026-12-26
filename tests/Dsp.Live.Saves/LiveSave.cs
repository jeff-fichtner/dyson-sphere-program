using System.Collections;
using System.Reflection;
using Dsp.GameCode;
using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dsp.Live.Saves;

/// <summary>
/// A save that is open as in the running game, with the player on a planet, and the live mod's tools to call on it.
/// It lives among the game's assemblies, so what goes in and out is text.
/// </summary>
public sealed class LiveSave : IDisposable
{
    private readonly LoadedGame _game;
    private readonly ToolCatalog _tools;
    private readonly Action<GameData> _lookout;
    private readonly List<string> _told = [];
    private PlanetUnderfoot _underfoot;

    /// <param name="save">A save file, which is only read.</param>
    /// <param name="tools">The mod's assembly with the tools.</param>
    /// <param name="planet">Where the player stands: a planet's id, or 0 for where the save has them.</param>
    public LiveSave(string save, Assembly tools, int planet)
    {
        DeepProfiler.watchEnabled = false;
        UnityLog.Take();
        // The game counts these as it loads the pictures of a Dyson sphere's nodes and frames.
        DysonSphereSegmentRenderer.nodeProtoCount = 1;
        DysonSphereSegmentRenderer.frameProtoCount = 3;
        _game = LoadedGame.Open(save);
        _tools = ToolCatalog.From(tools);
        _lookout = Lookout(tools);
        Screens.Show();
        AccountData.me = _game.Data.account;
        GameMain.gameScenario = new GameScenarioLogic(_game.Data) { propertyLogic = new PropertyLogic() };
        _underfoot = Stand(planet);
        RefuseErrors("load the save");
    }

    /// <summary>Calls a tool as the mod does and returns its answer's JSON. What the game's code logs as an error fails the call.</summary>
    public string Call(string tool, string arguments)
    {
        var result = _tools.Call(tool, JObject.Parse(arguments));
        var answer = result is IEnumerator steps and not IEnumerable ? Follow(steps) : result as Answer ?? new Answer(result);
        var text = answer.Data is null ? "null" : McpEndpoint.Write(answer.Data);
        RefuseErrors($"run {tool}");
        return text;
    }

    /// <summary>What is different since the look before, as the events tool tells it: a line for each, its kind first.</summary>
    public string[] Look()
    {
        _told.Clear();
        _lookout.Invoke(_game.Data);
        RefuseErrors("look for events");
        return _told.ToArray();
    }

    /// <summary>Goes on to another planet.</summary>
    public void GoTo(int planet)
    {
        _underfoot.Dispose();
        _underfoot = Stand(planet);
    }

    /// <summary>Writes the game as it is now to a new file.</summary>
    public void Write(string path)
    {
        _underfoot.Dispose();
        try
        {
            _game.Write(path);
        }
        finally
        {
            _underfoot = Stand(_underfoot.Planet.id);
        }
        RefuseErrors("write the save");
    }

    public void Dispose()
    {
        _tools.Unload();
        _underfoot.Dispose();
        UnityLog.Take();
    }

    private Action<GameData> Lookout(Assembly tools)
    {
        var lookout = tools.GetType("Dsp.Live.Tools.Lookout", true)!;
        Action<string, string> tell = (kind, what) => _told.Add($"{kind}: {what}");
        return lookout.GetMethod("Look")!.CreateDelegate<Action<GameData>>(Activator.CreateInstance(lookout, tell));
    }

    private PlanetUnderfoot Stand(int planet)
    {
        var data = _game.Data;
        var on = planet == 0 ? data.localPlanet : data.galaxy.PlanetById(planet);
        return new PlanetUnderfoot(data, on ?? throw new InvalidOperationException(planet == 0 ? "The player isn't on a planet in this save" : $"There is no planet {planet}"));
    }

    /// <summary>Takes a tool through its frames, which follow each other at once.</summary>
    private static Answer Follow(IEnumerator steps)
    {
        var open = new Stack<IEnumerator>([steps]);
        while (open.Count > 0)
        {
            if (!open.Peek().MoveNext())
            {
                open.Pop();
                continue;
            }
            switch (open.Peek().Current)
            {
                case Answer answer:
                    return answer;
                case IEnumerator inner and not CustomYieldInstruction:
                    open.Push(inner);
                    break;
            }
        }
        return new Answer("Done");
    }

    private static void RefuseErrors(string what)
    {
        var errors = UnityLog.Take();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"The game's code couldn't {what} without errors: {string.Join("; ", errors.Distinct().Take(3))}");
        }
    }
}
