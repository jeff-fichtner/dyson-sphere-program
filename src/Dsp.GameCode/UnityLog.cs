using Dsp.Extract;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Dsp.GameCode;

/// <summary>What the game's code writes to Unity's log. Its errors are kept, as it goes on after most of them.</summary>
public static class UnityLog
{
    private static readonly List<string> Errors = [];

    [StandsInFor("UnityEngine.DebugLogHandler", "Internal_Log")]
    public static void Log(LogType level, LogOption options, string message, Object about)
    {
        if (level is LogType.Error or LogType.Assert or LogType.Exception)
        {
            Errors.Add(message);
        }
    }

    [StandsInFor("UnityEngine.DebugLogHandler", "Internal_LogException")]
    public static void LogException(Exception exception, Object about)
    {
        Errors.Add(exception.ToString());
    }

    /// <summary>The errors since this was last asked.</summary>
    public static IReadOnlyList<string> Take()
    {
        var errors = Errors.ToList();
        Errors.Clear();
        return errors;
    }
}
