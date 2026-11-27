using System.Text;
using Dsp.Core.Saves;

namespace Dsp.Core.Tests;

public sealed class SaveHeaderReaderTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("dsp-saves-");

    public void Dispose()
    {
        _temp.Delete(recursive: true);
    }

    [Fact]
    public void AHeader_ReadsAsTheGameWroteIt()
    {
        var path = Write("run", peaceful: false, sandbox: false, gameTick: 60L * 3600 * 18, png: [0x89, 0x50, 0x4E, 0x47]);

        var h = SaveHeaderReader.Read(path);

        Assert.Equal("run", h.Name);
        Assert.True(h.Complete);
        Assert.Equal("0.10.35.29151", h.GameVersion);
        Assert.Equal(18, h.PlayTime.TotalHours, 3);
        Assert.Equal(new DateTime(2026, 11, 27, 4, 0, 0, DateTimeKind.Utc), h.SavedAt);
        Assert.False(h.Peaceful);
        Assert.False(h.Sandbox);
        Assert.Equal(4, h.ScreenshotBytes);
        var g = h.Galaxy!;
        Assert.Equal(68139460, g.Seed);
        Assert.Equal(64, g.StarCount);
        Assert.Equal(1.5, g.ResourceMultiplier);
        Assert.Equal(2.0, g.Combat!.Aggressiveness);
        Assert.Equal(2, g.GoalLevel);
        Assert.Equal("0.10.30.22292", g.CreatedWithVersion);
    }

    [Fact]
    public void TheScreenshot_IsReturnedOnlyWhenAskedFor()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
        var path = Write("shot", peaceful: true, sandbox: false, gameTick: 60, png: png);

        SaveHeaderReader.ReadWithScreenshot(path, out var screenshot);

        Assert.Equal(png, screenshot);
    }

    [Fact]
    public void AFileShorterThanItsRecordedSize_IsMarkedIncomplete()
    {
        var path = Write("cut", peaceful: true, sandbox: true, gameTick: 60, png: [], extraRecordedBytes: 1000);

        var h = SaveHeaderReader.Read(path);

        Assert.False(h.Complete);
        Assert.True(h.Sandbox);
        Assert.True(h.Peaceful);
    }

    [Fact]
    public void AFileThatIsNotASave_IsRefusedByName()
    {
        var path = Path.Combine(_temp.FullName, "notes.dsv");
        File.WriteAllText(path, "not a save at all");

        var ex = Assert.Throws<InvalidDataException>(() => SaveHeaderReader.Read(path));

        Assert.Contains("doesn't start with VFSAVE", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A save's start as the game writes it: header version 7, galaxy description version 10.</summary>
    private string Write(string name, bool peaceful, bool sandbox, long gameTick, byte[] png, long extraRecordedBytes = 0)
    {
        var path = Path.Combine(_temp.FullName, name + ".dsv");
        using (var stream = File.Create(path))
        using (var w = new BinaryWriter(stream, Encoding.UTF8))
        {
            w.Write("VFSAVE".ToCharArray());
            w.Write(0L);
            w.Write(7);
            w.Write(sandbox);
            w.Write(peaceful);
            w.Write(0);
            w.Write(10);
            w.Write(35);
            w.Write(29151);
            w.Write(gameTick);
            w.Write(new DateTime(2026, 11, 27, 4, 0, 0).Ticks);
            w.Write(png.Length);
            w.Write(png);
            WriteAccount(w);
            w.Write(12345UL);
            w.Write(4);
            w.Write(0);
            WriteAccount(w);
            w.Write("game name");
            w.Write(10);
            w.Write(new DateTime(2024, 6, 1).Ticks);
            w.Write(0);
            w.Write(10);
            w.Write(30);
            w.Write(22292);
            w.Write(1);
            w.Write(68139460);
            w.Write(64);
            w.Write(1033);
            w.Write(1);
            w.Write(1.5f);
            w.Write(2);
            w.Write(1);
            w.Write(2);
            w.Write(true);
            w.Write(peaceful);
            w.Write(sandbox);
            w.Write(0);
            foreach (var value in new[] { 2f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f })
            {
                w.Write(value);
            }
            w.Write(2);
            w.Write(new byte[64]);
            w.Flush();
            stream.Position = 6;
            w.Write(stream.Length + extraRecordedBytes);
        }
        return path;
    }

    private static void WriteAccount(BinaryWriter w)
    {
        w.Write(0);
        w.Write(1);
        w.Write(76561190000000000UL);
        w.Write("player");
    }
}
