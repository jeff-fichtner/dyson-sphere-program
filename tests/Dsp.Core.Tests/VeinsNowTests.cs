using Dsp.Core.Saves;
using Dsp.Extract;

namespace Dsp.Core.Tests;

/// <summary>What a save's planets hold: the scan's amounts, or a factory's own veins where there is one.</summary>
public class VeinsNowTests
{
    private const int Iron = 1;
    private const int Coal = 6;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AFactorysVeins_AddUpByGroup_WithoutThoseMinedEmpty(byte version)
    {
        (int Id, short Type, short Group, int Amount)[] veins = [(1, Coal, 2, 500), (2, Iron, 1, 30), (0, Iron, 1, 0), (4, Iron, 1, 12)];
        var bytes = VeinPool(version, veins);
        using var r = new BinaryReader(new MemoryStream(bytes));

        var groups = SaveProgressReader.ReadVeins(r, "a save");

        Assert.Equal([new VeinGroup(Iron, 2, 42), new VeinGroup(Coal, 1, 500)], groups);
        Assert.Equal(bytes.Length, r.BaseStream.Position);
    }

    [Fact]
    public void APlanetWithAFactory_HoldsWhatItsFactoryLeft_AndTheOthersWhatTheScanFound()
    {
        var scanned = new Dictionary<int, IReadOnlyList<VeinGroup>>
        {
            [102] = [new VeinGroup(Iron, 3, 900)],
            [103] = [new VeinGroup(Coal, 5, 700)],
        };

        var now = Progress(scanned, [Factory(102, new VeinGroup(Iron, 2, 40)), Factory(204, new VeinGroup(Coal, 1, 8))]).VeinsNow();

        Assert.Equal([102, 103, 204], now.Keys.Order());
        Assert.Equal([new VeinGroup(Iron, 2, 40)], now[102]);
        Assert.Equal([new VeinGroup(Coal, 5, 700)], now[103]);
        Assert.Equal([new VeinGroup(Coal, 1, 8)], now[204]);
        Assert.Equal(scanned, Progress(scanned, null).VeinsNow());
    }

    /// <summary>A vein pool as the game writes one: its sizes, its veins from slot 1 on, the free slots, then 20 bytes of animation a vein.</summary>
    private static byte[] VeinPool(byte version, (int Id, short Type, short Group, int Amount)[] veins)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(64);
        w.Write(veins.Length + 1);
        w.Write(1);
        foreach (var vein in veins)
        {
            w.Write(version);
            w.Write(vein.Id);
            w.Write(vein.Type);
            w.Write((short)0);
            w.Write(vein.Group);
            w.Write(vein.Amount);
            // Its product, its position, then its miners.
            w.Write(new byte[4 + 12 + (version >= 1 ? 28 : 20)]);
        }
        w.Write(3);
        w.Write(new byte[veins.Length * 20]);
        return stream.ToArray();
    }

    private static SavedFactory Factory(int planet, params VeinGroup[] veins)
    {
        var none = new Dictionary<int, int>();
        var nothing = new Dictionary<int, long>();
        return new SavedFactory(planet, none, none, [], new Dictionary<int, ItemFlow>(), new ItemFlow([], []), nothing, nothing, veins);
    }

    private static SaveProgress Progress(IReadOnlyDictionary<int, IReadOnlyList<VeinGroup>> scanned, IReadOnlyList<SavedFactory>? factories)
    {
        var header = new SaveHeader
        {
            Name = "a save",
            Path = "a save.dsv",
            SizeBytes = 0,
            Complete = true,
            HeaderVersion = 7,
            GameVersion = "0.10.35.29151",
            PlayTime = TimeSpan.Zero,
            SavedAt = DateTime.UnixEpoch,
            Sandbox = false,
            Peaceful = false,
            ScreenshotBytes = 0,
        };
        var upgrades = new SaveUpgrades(0, 1, 1, 1, 1, 1, 1, false, 1, 0, false);
        return new SaveProgress(header, 0, 0, new HashSet<int>(), new Dictionary<int, ResearchState>(), 0, [], upgrades, scanned, new Dictionary<int, ItemFlow>(), factories?.Count ?? 0, new ItemFlow([], []), factories);
    }
}
