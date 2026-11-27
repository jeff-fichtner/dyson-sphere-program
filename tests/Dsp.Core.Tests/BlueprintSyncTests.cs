using Dsp.Core.Blueprints;

namespace Dsp.Core.Tests;

public sealed class BlueprintSyncTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("dsp-sync-");

    private string Game => Path.Combine(_temp.FullName, "game");
    private string RepoBlueprints => Path.Combine(_temp.FullName, "repo");

    public void Dispose()
    {
        _temp.Delete(recursive: true);
    }

    [Fact]
    public void BlueprintsOnlyInTheGame_AreCopiedIntoTheLibrary_AndTheBuildersIntoWip()
    {
        Put(Game, "Smelt/Copper.txt", "Copper 180.txt");
        Put(Game, "AI/Gears.txt", "Glass 360.txt");

        var plan = BlueprintSync.Plan(Game, RepoBlueprints);
        var written = BlueprintSync.Apply(plan);

        Assert.Equal(2, written.Count);
        Assert.True(File.Exists(Path.Combine(RepoBlueprints, "library", "Smelt", "Copper.txt")));
        Assert.True(File.Exists(Path.Combine(RepoBlueprints, "wip", "AI", "Gears.txt")));
        var again = BlueprintSync.Plan(Game, RepoBlueprints);
        Assert.Empty(again.Copies);
        Assert.Equal(2, again.InStep);
    }

    [Fact]
    public void DifferingCopies_AreReportedAndLeftAlone()
    {
        Put(Game, "Copper.txt", "Copper 180 mk3.txt");
        Put(Path.Combine(RepoBlueprints, "library"), "Copper.txt", "Copper 180.txt");
        var repoCopy = Path.Combine(RepoBlueprints, "library", "Copper.txt");
        var before = File.ReadAllText(repoCopy);

        var plan = BlueprintSync.Plan(Game, RepoBlueprints);
        BlueprintSync.Apply(plan);

        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal("Copper.txt", conflict.RelativePath);
        Assert.Equal(["game", "library"], conflict.Sides.Select(s => s.Where));
        Assert.Equal(before, File.ReadAllText(repoCopy));
        Assert.Empty(plan.Copies);
    }

    [Fact]
    public void BlueprintsOnlyInTheRepo_AreReportedAndNeverWrittenIntoTheGame()
    {
        Put(Path.Combine(RepoBlueprints, "library"), "Old.txt", "Copper 180.txt");

        var plan = BlueprintSync.Plan(Game, RepoBlueprints);
        BlueprintSync.Apply(plan);

        Assert.Equal(["Old.txt"], plan.RepoOnly);
        Assert.False(Directory.Exists(Game));
    }

    [Fact]
    public void AFileThatAppearsBeforeTheCopy_IsNotOverwritten()
    {
        Put(Game, "Copper.txt", "Copper 180.txt");
        var plan = BlueprintSync.Plan(Game, RepoBlueprints);
        var target = Path.Combine(RepoBlueprints, "library", "Copper.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "written in between");

        Assert.Throws<IOException>(() => BlueprintSync.Apply(plan));

        Assert.Equal("written in between", File.ReadAllText(target));
    }

    private static void Put(string folder, string relativePath, string libraryFile)
    {
        var target = Path.Combine(folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Path.Combine(Repo.Library, libraryFile), target);
    }
}
