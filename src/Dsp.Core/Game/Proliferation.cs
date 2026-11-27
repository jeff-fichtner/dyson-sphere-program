namespace Dsp.Core.Game;

public enum ProliferatorMode
{
    /// <summary>Sprayed inputs yield extra products where the recipe allows it, and speed it up where it doesn't.</summary>
    ExtraProducts,

    /// <summary>Sprayed inputs speed every recipe up.</summary>
    Speedup,
}

/// <summary>A proliferator sprayed on every input of a plan, and how it is used.</summary>
public sealed record ProliferatorUse(int ItemId, ProliferatorMode Mode);

/// <summary>
/// What spraying does, by proliferator level (1 for Mk.I, 2 for Mk.II, 4 for Mk.III): the game's
/// own tables, from its Cargo class.
/// </summary>
public static class Proliferation
{
    private static readonly double[] Extra = [0.0, 0.125, 0.2, 0.225, 0.25, 0.275, 0.3, 0.325, 0.35, 0.375, 0.4];
    private static readonly double[] Speed = [0.0, 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5];
    private static readonly double[] Power = [1.0, 1.3, 1.7, 2.1, 2.5, 2.9, 3.3, 3.7, 4.1, 4.5, 4.9];

    /// <summary>The extra share of products (0.25 is 25% more).</summary>
    public static double ExtraProducts(int level)
    {
        return Extra[Level(level)];
    }

    /// <summary>The extra share of speed (1.0 is twice as fast).</summary>
    public static double Speedup(int level)
    {
        return Speed[Level(level)];
    }

    /// <summary>How many times its usual power a machine draws working on sprayed inputs.</summary>
    public static double PowerRatio(int level)
    {
        return Power[Level(level)];
    }

    /// <summary>Whether an item is a proliferator: it has a level and sprays some number of items.</summary>
    public static bool IsProliferator(Item item)
    {
        return item.Ability is > 0 and <= 10 && item.HpMax > 0 && !item.CanBuild && item.Type == "Material" && item.Name.StartsWith("Proliferator", StringComparison.Ordinal);
    }

    private static int Level(int level)
    {
        return level is >= 0 and <= 10 ? level : throw new ArgumentOutOfRangeException(nameof(level), level, "A proliferator level runs from 0 to 10");
    }
}
