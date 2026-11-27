namespace Dsp.Core.Game;

public static class RecipeTypes
{
    /// <summary>The kind of machine with "a" or "an" before it.</summary>
    public static string AMachineKind(RecipeType type)
    {
        var kind = MachineKind(type);
        return ("aeiou".Contains(kind[0], StringComparison.Ordinal) ? "an " : "a ") + kind;
    }

    /// <summary>The kind of machine that runs a recipe type, in plain words.</summary>
    public static string MachineKind(RecipeType type)
    {
        return type switch
        {
            RecipeType.Smelt => "smelter",
            RecipeType.Chemical => "chemical plant",
            RecipeType.Refine => "refinery",
            RecipeType.Assemble => "assembler",
            RecipeType.Particle => "particle collider",
            RecipeType.Exchange => "energy exchanger",
            RecipeType.PhotonStore => "ray receiver",
            RecipeType.Fractionate => "fractionator",
            RecipeType.Research => "lab",
            _ => $"[{type} machine]",
        };
    }
}
