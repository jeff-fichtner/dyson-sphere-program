using Dsp.Core.Blueprints;
using Dsp.Core.Builder;

namespace Dsp.Core.Tests;

public class BlueprintRetargetTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 1, 0, 0, DateTimeKind.Local);

    private static int Recipe(string name)
    {
        return Fixtures.Data.FindRecipe(name).Id;
    }

    private static int Item(string name)
    {
        return Fixtures.Data.FindItem(name).Id;
    }

    private static RetargetResult Retarget(Blueprint source, string recipe, string? from = null, string? machine = null, string? name = null)
    {
        return BlueprintRetarget.Retarget(source, Fixtures.Data, new RetargetRequest
        {
            RecipeId = Recipe(recipe),
            FromRecipeId = from is null ? null : Recipe(from),
            MachineItemId = machine is null ? null : Item(machine),
            Name = name,
        }, Now);
    }

    [Fact]
    public void Circuits360_ToGears_ChangesTheAssemblersAndLeavesTheSmelters()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Gear");

        Assert.Empty(result.Refusals);
        var bp = result.Blueprint!;
        Assert.Equal(6, bp.Buildings.Count(b => b.RecipeId == Recipe("Gear")));
        Assert.Equal(6, bp.Buildings.Count(b => b.RecipeId == Recipe("Copper Ingot")));
        Assert.Contains("Changed 6 × Assembling Machine Mk.I from Circuit Board to Gear", result.Changes);
        // Six Mk.I assemblers at 45 gears a minute each; the copper smelters now feed nothing.
        Assert.Contains(result.Report!.Outputs, r => r is { Item: "Gear", PerMinute: 270 });
        Assert.Contains(result.Report.Outputs, r => r is { Item: "Copper Ingot", PerMinute: 360 });
    }

    [Fact]
    public void TheHeader_NamesTheNewRecipeAndTheSource()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Gear");

        var header = result.Blueprint!.Header;
        Assert.Equal("Gear (Circuits 360)", header.ShortDescription);
        Assert.Equal(Item("Gear"), header.Icons[0]);
        Assert.Equal(Now, header.Time);
        Assert.Equal(Fixtures.Data.GameVersion, header.GameVersion);
    }

    [Fact]
    public void AGivenName_IsUsed()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Gear", name: "Gears 540");

        Assert.Equal("Gears 540", result.Blueprint!.Header.ShortDescription);
    }

    [Fact]
    public void ALayoutWithNoRecipes_GetsTheRecipe_AndANewTier()
    {
        var result = Retarget(Fixtures.Library("Assembler 12 mk3.txt"), "Electric Motor", machine: "Assembling Machine Mk.III");

        Assert.Empty(result.Refusals);
        var machines = result.Blueprint!.Buildings.Where(b => b.RecipeId == Recipe("Electric Motor")).ToList();
        Assert.Equal(12, machines.Count);
        Assert.All(machines, m => Assert.Equal(Item("Assembling Machine Mk.III"), m.ItemId));
        Assert.Contains("Set 12 × Assembling Machine Mk.II to Electric Motor", result.Changes);
        Assert.Contains(result.Warnings, w => w.StartsWith("The machines had no recipe set", StringComparison.Ordinal));
        Assert.Equal(Item("Electric Motor"), result.Blueprint.Header.Icons[0]);
    }

    [Fact]
    public void TheSourceBlueprint_IsLeftAsItWas()
    {
        var source = Fixtures.Library("Circuits 360.txt");
        var before = BlueprintCodec.WriteContentBytes(source);

        Retarget(source, "Gear");

        Assert.Equal(before, BlueprintCodec.WriteContentBytes(source));
    }

    [Fact]
    public void SorterFilters_MoveToTheNewRecipesItems()
    {
        var bp = Synthetic(Recipe("Circuit Board"), Item("Iron Ingot"), Item("Copper Ingot"), Item("Circuit Board"));

        var result = Retarget(bp, "Gear");

        var filters = result.Blueprint!.Buildings.Where(b => b.FilterId > 0).Select(b => b.FilterId).ToList();
        Assert.Equal([Item("Iron Ingot"), Item("Copper Ingot"), Item("Gear")], filters);
        Assert.Contains("Moved 1 sorter filter(s) from Circuit Board to Gear", result.Changes);
        Assert.Contains("1 sorter(s) still filter Copper Ingot, which Gear doesn't use", result.Warnings);
    }

    [Fact]
    public void ARecipeWithMoreInputs_IsWarnedAbout()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Electric Motor");

        Assert.Contains(result.Warnings, w => w.StartsWith("Electric Motor takes 3 inputs and the layout was fed 2", StringComparison.Ordinal));
    }

    [Fact]
    public void NoMachineOfTheRightKind_IsRefused()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Plastic");

        Assert.Null(result.Blueprint);
        Assert.Equal("\"Circuits 360\" has no chemical plant to run Plastic", Assert.Single(result.Refusals));
    }

    [Fact]
    public void MachinesRunningTwoRecipes_NeedToBeTold()
    {
        var bp = Synthetic(Recipe("Circuit Board"));
        bp.Buildings.Add(new BlueprintBuilding { Index = bp.Buildings.Count, ItemId = (short)Item("Assembling Machine Mk.I"), ModelIndex = 65, RecipeId = Recipe("Gear") });

        var refused = Retarget(bp, "Magnetic Coil");
        var told = Retarget(bp, "Magnetic Coil", from: "Gear");

        Assert.StartsWith("Its assemblers run Circuit Board and Gear", Assert.Single(refused.Refusals), StringComparison.Ordinal);
        Assert.Empty(told.Refusals);
        Assert.Single(told.Blueprint!.Buildings, b => b.RecipeId == Recipe("Magnetic Coil"));
        Assert.Single(told.Blueprint.Buildings, b => b.RecipeId == Recipe("Circuit Board"));
    }

    [Fact]
    public void AMachineOfTheWrongKind_IsRefused()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Gear", machine: "Plane Smelter");

        Assert.Equal("Plane Smelter can't run Gear (it needs an assembler)", Assert.Single(result.Refusals));
    }

    [Fact]
    public void AFromRecipeNoMachineRuns_IsRefused()
    {
        var result = Retarget(Fixtures.Library("Circuits 360.txt"), "Gear", from: "Magnetic Coil");

        Assert.Equal("No assembler in \"Circuits 360\" runs Magnetic Coil", Assert.Single(result.Refusals));
    }

    /// <summary>One Mk.I assembler on a recipe, and a Mk.I sorter for each filter given.</summary>
    private static Blueprint Synthetic(int recipeId, params int[] filters)
    {
        var bp = new Blueprint
        {
            Header = new BlueprintHeader { ShortDescription = "Synthetic", Icons = [0, 0, 0, 0, 0] },
            Areas = [new BlueprintArea { Width = 10, Height = 10 }],
        };
        bp.Buildings.Add(new BlueprintBuilding { Index = 0, ItemId = (short)Item("Assembling Machine Mk.I"), ModelIndex = 65, RecipeId = recipeId });
        foreach (var filter in filters)
        {
            bp.Buildings.Add(new BlueprintBuilding { Index = bp.Buildings.Count, ItemId = (short)Item("Sorter Mk.I"), ModelIndex = 41, FilterId = filter });
        }
        return bp;
    }
}
