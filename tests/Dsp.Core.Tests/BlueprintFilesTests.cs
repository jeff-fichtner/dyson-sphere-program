using Dsp.Core.Blueprints;

namespace Dsp.Core.Tests;

public sealed class BlueprintFilesTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("dsp-files-");

    public void Dispose()
    {
        _temp.Delete(recursive: true);
    }

    [Fact]
    public void WriteNew_WritesABlueprintThatReadsBack()
    {
        var bp = Fixtures.Library("Circuits 360.txt");
        var folder = Path.Combine(_temp.FullName, "AI");

        var path = BlueprintFiles.WriteNew(folder, bp);

        Assert.Equal(Path.Combine(folder, "Circuits 360.txt"), path);
        var again = BlueprintCodec.Parse(File.ReadAllText(path));
        Assert.Equal(BlueprintCodec.WriteContentBytes(bp), BlueprintCodec.WriteContentBytes(again));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public void WriteNew_NeverWritesOverAnExistingFile()
    {
        var bp = Fixtures.Library("Circuits 360.txt");
        var existing = Path.Combine(_temp.FullName, "Circuits 360.txt");
        File.WriteAllText(existing, "the user's own file");

        var second = BlueprintFiles.WriteNew(_temp.FullName, bp);
        var third = BlueprintFiles.WriteNew(_temp.FullName, bp);

        Assert.Equal("the user's own file", File.ReadAllText(existing));
        Assert.Equal(Path.Combine(_temp.FullName, "Circuits 360 2.txt"), second);
        Assert.Equal(Path.Combine(_temp.FullName, "Circuits 360 3.txt"), third);
    }

    [Fact]
    public void WriteNew_LeavesNothingBehindWhenTheCheckFails()
    {
        var bp = Fixtures.Library("Circuits 360.txt");

        var ex = Assert.Throws<IOException>(() => BlueprintFiles.WriteNew(_temp.FullName, bp, _ => "refused for the test"));

        Assert.Equal("refused for the test", ex.Message);
        Assert.Empty(Directory.GetFiles(_temp.FullName));
    }

    [Theory]
    [InlineData("Gear: fast/slow?", "Gear  fast slow")]
    [InlineData("...", "Blueprint")]
    [InlineData("Plain", "Plain")]
    public void SafeName_DropsCharactersWindowsRefuses(string name, string expected)
    {
        Assert.Equal(expected, BlueprintFiles.SafeName(name));
    }

    [Fact]
    public void Md5F_MatchesTheGamesOwnCode()
    {
        // Computed by the game's own MD5F.Compute("abc"), loaded from the installed game.
        Assert.Equal("F8D437E8A2D3C2138BC18EF62D8CFC64", Md5F.Compute("abc"));
    }
}
