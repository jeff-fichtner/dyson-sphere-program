using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Dsp.Extract;

/// <summary>Finds and loads <c>Dsp.GameCode</c>, which runs the installed game's code.</summary>
public static class GameCode
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, IGameCode> Loaded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The installed game's code, made ready once per process. The first use takes some seconds.</summary>
    public static IGameCode For(string install)
    {
        lock (Gate)
        {
            if (!Loaded.TryGetValue(install, out var code))
            {
                code = Load(install);
                Loaded[install] = code;
            }
            return code;
        }
    }

    private static IGameCode Load(string install)
    {
        var part = Path.Combine(AppContext.BaseDirectory, "game-code", "Dsp.GameCode.dll");
        if (!File.Exists(part))
        {
            throw new FileNotFoundException($"{part} is missing: this program was built without the game's files (DSP_INSTALL), so it can't run the game's code");
        }
        var host = new GameAssemblies(install, part).LoadOwnPart().GetType("Dsp.GameCode.GameCodeHost")!;
        try
        {
            return (IGameCode)Activator.CreateInstance(host, install)!;
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(e.InnerException);
            throw;
        }
    }
}
