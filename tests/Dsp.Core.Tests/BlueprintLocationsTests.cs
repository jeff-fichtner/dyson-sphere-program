using Dsp.Core.Blueprints;

namespace Dsp.Core.Tests;

public sealed class BlueprintLocationsTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("dsp-locations-");

    private string Game => Path.Combine(_temp.FullName, "game");
    private string Repo => Path.Combine(_temp.FullName, "repo");

    public void Dispose()
    {
        _temp.Delete(recursive: true);
    }

    [Fact]
    public void TheSameFileInBoth_IsInStep()
    {
        Put(Game, "Smelt/Copper.txt", "Copper 180.txt");
        Put(Path.Combine(Repo, "library"), "Smelt/Copper.txt", "Copper 180.txt");

        var entry = Assert.Single(BlueprintLocations.Scan(Game, Repo));

        Assert.Equal("Smelt/Copper.txt", entry.RelativePath);
        Assert.Equal(CopyStatus.InStep, entry.Status);
        Assert.Equal("Copper 180", entry.Name);
        Assert.Equal([BlueprintRoot.Game, BlueprintRoot.Library], entry.Copies.Select(c => c.Root));
    }

    [Fact]
    public void DifferentContentAtTheSamePath_Differs()
    {
        Put(Game, "Copper.txt", "Copper 180 mk3.txt");
        Put(Path.Combine(Repo, "library"), "Copper.txt", "Copper 180.txt");

        var entry = Assert.Single(BlueprintLocations.Scan(Game, Repo));

        Assert.Equal(CopyStatus.Differs, entry.Status);
    }

    [Fact]
    public void FilesOnOneSide_AreMarkedWithTheirSide()
    {
        Put(Game, "New.txt", "Copper 180.txt");
        Put(Path.Combine(Repo, "wip"), "Draft.txt", "Glass 360.txt");

        var entries = BlueprintLocations.Scan(Game, Repo).ToDictionary(e => e.RelativePath);

        Assert.Equal(CopyStatus.GameOnly, entries["New.txt"].Status);
        Assert.Equal(CopyStatus.RepoOnly, entries["Draft.txt"].Status);
        Assert.Equal(BlueprintRoot.Wip, entries["Draft.txt"].Copies.Single().Root);
    }

    [Fact]
    public void TheSameContentUnderAnotherName_IsPointedOut()
    {
        Put(Game, "Renamed.txt", "Copper 180.txt");
        Put(Path.Combine(Repo, "library"), "Copper 180.txt", "Copper 180.txt");

        var entries = BlueprintLocations.Scan(Game, Repo).ToDictionary(e => e.RelativePath);

        Assert.Equal(["Copper 180.txt"], entries["Renamed.txt"].SameContentAt);
        Assert.Equal(["Renamed.txt"], entries["Copper 180.txt"].SameContentAt);
    }

    [Fact]
    public void AFileThatIsNotABlueprint_IsReportedAndTheScanGoesOn()
    {
        Directory.CreateDirectory(Game);
        File.WriteAllText(Path.Combine(Game, "notes.txt"), "not a blueprint");
        Put(Game, "Copper.txt", "Copper 180.txt");

        var entries = BlueprintLocations.Scan(Game, Repo).ToDictionary(e => e.RelativePath);

        Assert.Equal(CopyStatus.Unreadable, entries["notes.txt"].Status);
        Assert.Contains("BLUEPRINT:", entries["notes.txt"].Problem, StringComparison.Ordinal);
        Assert.Equal(CopyStatus.GameOnly, entries["Copper.txt"].Status);
    }

    [Fact]
    public void FoldersThatDoNotExist_AreSkipped()
    {
        Assert.Empty(BlueprintLocations.Scan(Game, Repo));
    }

    private static void Put(string folder, string relativePath, string libraryFile)
    {
        var target = Path.Combine(folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Path.Combine(Dsp.Core.Tests.Repo.Library, libraryFile), target);
    }
}
