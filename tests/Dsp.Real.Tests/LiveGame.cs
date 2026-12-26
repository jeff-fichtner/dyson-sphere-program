using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>A save that is open with the live mod's tools at work on it, without the game's window (<c>Dsp.Live.Saves</c>).</summary>
internal sealed class LiveGame : IDisposable
{
    private static readonly Lazy<(ConstructorInfo Open, Assembly Tools)> Parts = new(Load);

    private readonly object _save;
    private readonly Func<string, string, string> _call;
    private readonly Action<string> _write;
    private readonly Action<int> _goTo;
    private readonly Func<string[]> _look;

    /// <param name="save">A save file, which is only read.</param>
    /// <param name="planet">The planet the player stands on; where the save has them for 0.</param>
    public LiveGame(string save, int planet = 0)
    {
        var (open, tools) = Parts.Value;
        _save = Plainly(() => open.Invoke([save, tools, planet]));
        _call = _save.GetType().GetMethod("Call")!.CreateDelegate<Func<string, string, string>>(_save);
        _write = _save.GetType().GetMethod("Write")!.CreateDelegate<Action<string>>(_save);
        _goTo = _save.GetType().GetMethod("GoTo")!.CreateDelegate<Action<int>>(_save);
        _look = _save.GetType().GetMethod("Look")!.CreateDelegate<Func<string[]>>(_save);
    }

    /// <summary>Calls a tool with its arguments and returns its answer.</summary>
    public JsonNode Call(string tool, object? arguments = null)
    {
        return JsonNode.Parse(_call(tool, Text(arguments)))!;
    }

    /// <summary>What a tool says when it refuses.</summary>
    public string Refusal(string tool, object? arguments = null)
    {
        var refusal = Assert.ThrowsAny<Exception>(() => _call(tool, Text(arguments)));
        Assert.Equal("ToolException", refusal.GetType().Name);
        return refusal.Message;
    }

    /// <summary>What the events' watch tells when it looks now, each as its kind and its words.</summary>
    public string[] Look()
    {
        return _look();
    }

    public void GoTo(int planet)
    {
        _goTo(planet);
    }

    /// <summary>Writes the game as it is now to a new save file.</summary>
    public void Write(string path)
    {
        _write(path);
    }

    public void Dispose()
    {
        ((IDisposable)_save).Dispose();
    }

    private static string Text(object? arguments)
    {
        return arguments is null ? "{}" : System.Text.Json.JsonSerializer.Serialize(arguments);
    }

    private static (ConstructorInfo Open, Assembly Tools) Load()
    {
        var install = Machine.Settings.Install;
        var context = AssemblyLoadContext.GetLoadContext(GameCode.For(install).GetType().Assembly)!;
        var parts = Path.Combine(AppContext.BaseDirectory, "live-tools");
        var mods = Path.Combine(install, "BepInEx", "core");
        context.Resolving += (_, name) =>
        {
            var file = Path.Combine(mods, name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
        context.LoadFromAssemblyPath(Path.Combine(parts, "Dsp.Live.Protocol.dll"));
        var tools = context.LoadFromAssemblyPath(Path.Combine(parts, "Dsp.Live.Tools.dll"));
        var harness = context.LoadFromAssemblyPath(Path.Combine(parts, "Dsp.Live.Saves.dll"));
        return (harness.GetType("Dsp.Live.Saves.LiveSave")!.GetConstructors().Single(), tools);
    }

    private static T Plainly<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(e.InnerException);
            throw;
        }
    }
}
