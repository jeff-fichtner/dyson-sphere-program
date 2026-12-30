using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>Unity's curves and colour ranges: the game's descriptions hold some, for effects only, so they stay empty.</summary>
public static class UnityCurves
{
    [StandsInFor("UnityEngine.AnimationCurve", "Internal_Create")]
    public static nint Create(Keyframe[] keys)
    {
        return 1;
    }

    [StandsInFor("UnityEngine.AnimationCurve", "Internal_Destroy")]
    public static void Destroy(nint curve)
    {
    }

    [StandsInFor("UnityEngine.Gradient", "Init")]
    public static nint CreateGradient()
    {
        return 1;
    }

    [StandsInFor("UnityEngine.Gradient", "Evaluate_Injected")]
    public static void ColourAt(Gradient self, float time, out Color ret)
    {
        ret = Color.white;
    }

    [StandsInFor("UnityEngine.Gradient", "Cleanup")]
    public static void DestroyGradient(Gradient self)
    {
    }
}
