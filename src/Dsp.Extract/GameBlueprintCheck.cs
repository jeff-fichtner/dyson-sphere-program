using System.Reflection;

namespace Dsp.Extract;

/// <summary>
/// Reads a blueprint string with the installed game's own blueprint code, loaded from its
/// assembly, so what the tools write is checked by the same code that will paste it.
/// </summary>
public sealed class GameBlueprintCheck
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, GameBlueprintCheck> Loaded = new(StringComparer.OrdinalIgnoreCase);

    private readonly Type _blueprintData;
    private readonly MethodInfo _fromBase64;
    private readonly FieldInfo _buildings;

    private GameBlueprintCheck(string managed)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            var path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        var game = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
        _blueprintData = game.GetType("BlueprintData") ?? throw new InvalidOperationException("The game's code has no BlueprintData");
        _fromBase64 = _blueprintData.GetMethod("FromBase64String") ?? throw new InvalidOperationException("The game's BlueprintData has no FromBase64String");
        _buildings = _blueprintData.GetField("buildings") ?? throw new InvalidOperationException("The game's BlueprintData has no buildings");
    }

    /// <summary>The check for an installed game, loaded once per process.</summary>
    public static GameBlueprintCheck For(string install)
    {
        var managed = Path.Combine(install, "DSPGAME_Data", "Managed");
        lock (Gate)
        {
            if (!Loaded.TryGetValue(managed, out var check))
            {
                check = new GameBlueprintCheck(managed);
                Loaded[managed] = check;
            }
            return check;
        }
    }

    /// <summary>Null when the game reads the blueprint with the expected number of buildings; otherwise why not.</summary>
    public string? Problem(string text, int expectedBuildings)
    {
        lock (Gate)
        {
            var blueprint = Activator.CreateInstance(_blueprintData)!;
            var result = _fromBase64.Invoke(blueprint, [text])?.ToString();
            if (result != "OK")
            {
                return $"The game's own blueprint code refuses it: {result}";
            }
            var count = ((Array?)_buildings.GetValue(blueprint))?.Length ?? 0;
            return count == expectedBuildings ? null : $"The game's own blueprint code reads {count} buildings, not {expectedBuildings}";
        }
    }
}
