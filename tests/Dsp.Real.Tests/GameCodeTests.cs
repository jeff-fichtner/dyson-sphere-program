using Dsp.Core.Blueprints;
using Dsp.Core.Builder;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>What the tools write, read by the installed game's own blueprint code.</summary>
public class GameCodeTests
{
    private static GameBlueprintCheck Check => GameBlueprintCheck.For(Machine.Settings.Install);

    public static TheoryData<string> LibraryFiles()
    {
        var library = Path.Combine(Machine.Settings.RepoBlueprints, "library");
        var data = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(library, "*.txt", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(library, path));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(LibraryFiles))]
    public void EveryLibraryBlueprint_WrittenByOurCode_IsReadByTheGame(string file)
    {
        var path = Path.Combine(Machine.Settings.RepoBlueprints, "library", file);
        var bp = BlueprintCodec.Parse(File.ReadAllText(path));

        var written = BlueprintCodec.Write(bp);

        Assert.Null(Check.Problem(written, bp.Buildings.Count));
    }

    [Fact]
    public void ARetargetedBlueprint_IsReadByTheGame()
    {
        var path = Path.Combine(Machine.Settings.RepoBlueprints, "library", "Assembler 12 mk3.txt");
        var data = Machine.Fresh;
        var result = BlueprintRetarget.Retarget(BlueprintCodec.Parse(File.ReadAllText(path)), data, new RetargetRequest
        {
            RecipeId = data.FindRecipe("Electric Motor").Id,
            MachineItemId = data.FindItem("Assembling Machine Mk.III").Id,
        }, DateTime.Now);

        Assert.Null(Check.Problem(BlueprintCodec.Write(result.Blueprint!), result.Blueprint!.Buildings.Count));
    }

    [Theory]
    [MemberData(nameof(LibraryFiles))]
    public void EveryStretchableLibraryBlueprint_StretchedEitherWay_IsReadByTheGame(string file)
    {
        var path = Path.Combine(Machine.Settings.RepoBlueprints, "library", file);
        var source = BlueprintCodec.Parse(File.ReadAllText(path));

        foreach (var machines in new[] { 1, 10 })
        {
            var result = BlueprintStretch.Stretch(source, Machine.Fresh, machines, null, DateTime.Now);
            if (result.Blueprint is null)
            {
                continue;
            }
            Assert.Null(Check.Problem(BlueprintCodec.Write(result.Blueprint), result.Blueprint.Buildings.Count));
        }
    }

    [Fact]
    public void ATamperedBlueprint_IsRefusedByTheGame()
    {
        var path = Path.Combine(Machine.Settings.RepoBlueprints, "library", "Circuits 360.txt");
        var text = File.ReadAllText(path);
        var tampered = text[..^1] + (text[^1] == '0' ? '1' : '0');

        Assert.Contains("refuses", Check.Problem(tampered, 0), StringComparison.Ordinal);
    }
}
