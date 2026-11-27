using Dsp.Core.Blueprints;

namespace Dsp.Core.Tests;

public class BlueprintCodecTests
{
    public static TheoryData<string> LibraryFiles()
    {
        var data = new TheoryData<string>();
        foreach (var path in Repo.LibraryBlueprints())
        {
            data.Add(Path.GetRelativePath(Repo.Library, path));
        }
        return data;
    }

    [Fact]
    public void Library_HoldsBlueprints()
    {
        Assert.True(Repo.LibraryBlueprints().Count() >= 100);
    }

    [Theory]
    [MemberData(nameof(LibraryFiles))]
    public void EveryLibraryBlueprint_ParsesWithAMatchingChecksum(string file)
    {
        var text = File.ReadAllText(Path.Combine(Repo.Library, file));

        var bp = BlueprintCodec.Parse(text);

        Assert.NotEmpty(bp.Areas);
        Assert.All(bp.Buildings, b => Assert.InRange(b.OutputObjIndex, -1, bp.Buildings.Count - 1));
    }

    [Theory]
    [MemberData(nameof(LibraryFiles))]
    public void EveryLibraryBlueprint_WritesBackToTheSameContent(string file)
    {
        var text = File.ReadAllText(Path.Combine(Repo.Library, file));
        var bp = BlueprintCodec.Parse(text);

        var written = BlueprintCodec.Write(bp);
        var again = BlueprintCodec.Parse(written);

        Assert.Equal(BlueprintCodec.WriteContentBytes(bp), BlueprintCodec.WriteContentBytes(again));
        Assert.Equal(bp.Header.ShortDescription, again.Header.ShortDescription);
        Assert.Equal(bp.Header.Description, again.Header.Description);
        Assert.Equal(bp.Header.Icons, again.Header.Icons);
        Assert.Equal(bp.Header.Time, again.Header.Time);
    }

    /// <summary>Blueprints already in the current format; the game rewrites older ones in it too.</summary>
    public static TheoryData<string> CurrentFormatFiles()
    {
        var data = new TheoryData<string>();
        foreach (var path in Repo.LibraryBlueprints())
        {
            var bp = BlueprintCodec.Parse(File.ReadAllText(path));
            if (bp.ContentVersion == 2 && bp.Buildings.All(b => b.RecordVersion == -102))
            {
                data.Add(Path.GetRelativePath(Repo.Library, path));
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(CurrentFormatFiles))]
    public void CurrentFormatBlueprints_ExportByteForByteAsTheGameDid(string file)
    {
        var text = File.ReadAllText(Path.Combine(Repo.Library, file));
        var bp = BlueprintCodec.Parse(text);

        Assert.Equal(BlueprintCodec.ReadContentBytes(text), BlueprintCodec.WriteContentBytes(bp));
    }

    [Fact]
    public void AChangedCharacter_FailsTheChecksum()
    {
        var path = Repo.LibraryBlueprints().First();
        var text = File.ReadAllText(path);
        var tampered = text.Replace("BLUEPRINT:", "BLUEPRINT:", StringComparison.Ordinal);
        var comma = tampered.IndexOf(',', StringComparison.Ordinal);
        tampered = tampered[..(comma + 1)] + (tampered[comma + 1] == '1' ? '2' : '1') + tampered[(comma + 2)..];

        var ex = Assert.Throws<BlueprintFormatException>(() => BlueprintCodec.Parse(tampered));
        Assert.Contains("checksum", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Md5F_DiffersFromStandardMd5()
    {
        var standard = Convert.ToHexString(System.Security.Cryptography.MD5.HashData("abc"u8));

        Assert.NotEqual(standard, Md5F.Compute("abc"));
        Assert.Matches("^[0-9A-F]{32}$", Md5F.Compute("abc"));
    }
}
