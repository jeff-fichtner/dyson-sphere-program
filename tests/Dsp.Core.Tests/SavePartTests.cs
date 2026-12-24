using Dsp.Core.Game;
using Dsp.Extract;

namespace Dsp.Core.Tests;

/// <summary>The parts of a save that can be edited, on bytes made up here: what is written is what is read.</summary>
public class SavePartTests
{
    private static readonly Recipe Gear = new()
    {
        Id = 5,
        Name = "Gear",
        InternalName = "Gear",
        Type = RecipeType.Assemble,
        Handcraft = true,
        Explicit = false,
        TimeSpend = 60,
        Inputs = [new ItemCount(1101, 1)],
        Outputs = [new ItemCount(1201, 1)],
        GridIndex = 0,
        NonProductive = false,
    };

    [Fact]
    public void AStorage_ReadsBackAsWritten()
    {
        var location = At(SavePartKind.Inventory);
        var storage = new StoragePart
        {
            Version = 2,
            Links = [0, 0, 0, 0],
            Blocked = 1,
            Slots = [new StorageSlot { Item = 1101, Count = 40, StackSize = 100, Points = 12 }, new StorageSlot()],
        };

        var bytes = SaveFields.Write(storage, location);
        var read = (StoragePart)SavePartTypes.ReadProven(bytes, location);

        Assert.Equal(bytes, SaveFields.Write(read, location));
        Assert.Equal((1101, 40, 100, 12), (read.Slots[0].Item, read.Slots[0].Count, read.Slots[0].StackSize, read.Slots[0].Points));
        Assert.Equal(1, read.Blocked);
    }

    [Fact]
    public void BytesAPartDoesntUnderstand_AreRefused()
    {
        var location = At(SavePartKind.Soil);
        var bytes = SaveFields.Write(new SoilPart { Amount = 7 }, location);

        Assert.ThrowsAny<IOException>(() => SavePartTypes.ReadProven(bytes[..4], location));
        Assert.Throws<InvalidDataException>(() => SavePartTypes.ReadProven([.. bytes, 1], location));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void AMachineSetToARecipe_StartsEmptyOnIt(int version)
    {
        var location = At(SavePartKind.Assemblers);
        var machine = new AssemblerRecord { Version = version, Id = 1, Entity = 9, Speed = 10000, Time = 500, Cycles = 3 };

        machine.SetRecipe(Gear);
        var bytes = SaveFields.Write(new AssemblersPart { Records = [machine] }, location);
        var read = ((AssemblersPart)SavePartTypes.ReadProven(bytes, location)).Records[0];

        Assert.Equal((5, 0, 10000), (read.Recipe, read.Time, read.SpeedNow));
        Assert.Equal([1101], read.Inputs);
        Assert.Equal([1201], read.Outputs);
        Assert.Equal([0], read.Served);
    }

    [Fact]
    public void AConnection_KeepsItsPlaceForPlansAndBuildings()
    {
        foreach (var connection in new[] { new Connection(70_000, false, 14, true), new Connection(3, true, 2, false) })
        {
            Assert.Equal(connection, Connection.Read(connection.Pack()));
        }
    }

    [Theory]
    [InlineData(0, 0, -200, 0, 0)]
    [InlineData(0, 200, 0, 90, 0)]
    [InlineData(200, 0, 0, 0, 90)]
    [InlineData(-141.42136, -141.42136, 0, -45, -90)]
    public void APlace_IsShownAsLatitudeAndLongitude(float x, float y, float z, double latitude, double longitude)
    {
        Assert.Equal((latitude, longitude), Place.Of(new Vector3f { X = x, Y = y, Z = z }));
    }

    private static SavePartLocation At(SavePartKind kind)
    {
        return new SavePartLocation(kind, 0, 0, 0, 1);
    }
}
