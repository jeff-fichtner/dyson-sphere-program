using Dsp.Core.Game;
using Dsp.Core.Saves;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>
/// The edits the game's own code makes, on a save of this machine: buildings put up and taken down,
/// and the player moved. Each copy is read back by the reader here and by the game's code.
/// </summary>
public class WorldEditTests(ITestOutputHelper output) : IDisposable
{
    private static readonly GameData Data = Machine.Fresh;
    private static readonly SaveProgressReader Reader = SaveProgressReader.For(Machine.Settings.Install, Data);

    private readonly SaveEditor _editor = new(Reader, Data, () => GameCode.For(Machine.Settings.Install));
    private readonly SaveInspector _inspector = new(Reader, Data);
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Machine.Settings.EditedSaves, $"test-{Guid.NewGuid():N}")).FullName;

    private static string Save => Machine.SaveWithEveryKind;

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// The game reads a few things unlike it writes them (where items on the ground are drawn, the order
    /// of the plants collected, a logistics distributor's signal); they lie outside the parts compared here.
    /// </summary>
    [Fact]
    public void ASaveTheGamesCodeWrote_HasTheSamePartsWhenItIsWrittenAgain()
    {
        var first = Path.Combine(_folder, "first.dsv");
        var second = Path.Combine(_folder, "second.dsv");
        var game = GameCode.For(Machine.Settings.Install);

        game.Rewrite(Save, first, []);
        game.Rewrite(first, second, []);

        var once = SaveCopy.Open(Reader, first);
        var twice = SaveCopy.Open(Reader, second);
        Assert.Equal(once.Map.Parts, twice.Map.Parts);
        Assert.All(once.Map.Parts.Where(p => p.Kind != SavePartKind.Stations), p => Assert.True(once.SameBytes(p.Start, p.End, twice, p.Start, p.End), p.Name));
    }

    /// <summary>The game writes the soil before the item checklist; read the other way round, soil lands in the checklist.</summary>
    [Fact]
    public void SoilSetInASaveOfTheInstalledGame_IsReadByTheGame()
    {
        var current = Path.Combine(_folder, "current.dsv");
        GameCode.For(Machine.Settings.Install).Rewrite(Save, current, []);
        Assert.Equal(_inspector.Save(Save).Soil, _inspector.Save(current).Soil);

        var edited = Edit(current, new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 5_000 });

        Assert.Equal(5_000, _inspector.Save(edited.Path).Soil);
    }

    [Fact]
    public void ThePlayer_StandsOnTheOtherPlanet()
    {
        var player = _inspector.Save(Save).Player!;
        var planet = Planets(Save).First(p => p != player.Planet);

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Move, Planet = planet });

        Assert.Equal(planet, _inspector.Save(edited.Path).Player!.Planet);
        Assert.Single(edited.PartsChanged);
    }

    [Fact]
    public void ThePlayer_StandsAtThePlaceNamed()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Move, Planet = planet, Latitude = latitude + 1, Longitude = longitude });

        var player = _inspector.Save(edited.Path).Player!;
        Assert.Equal(latitude + 1, player.Latitude, 0.1);
        Assert.Equal(longitude, player.Longitude, 0.1);
    }

    [Fact]
    public void ABuilding_IsPutUpWithItsRecipeAndTakenDownAgain()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var had = Machines(Save, planet).Select(b => b.Id).ToHashSet();

        var added = Edit(Save, Add(planet, latitude, longitude) with { Recipe = "Gear" });
        var building = Assert.Single(Machines(added.Path, planet), b => !had.Contains(b.Id));
        Assert.Equal("Gear", building.Recipe);

        var removed = Edit(added.Path, new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [building.Id], Discard = true });
        Assert.Equal(had, Machines(removed.Path, planet).Select(b => b.Id).ToHashSet());
        Assert.Equal(_inspector.Save(added.Path).Inventory, _inspector.Save(removed.Path).Inventory);
    }

    /// <summary>The game's own tool would give the machine that stands the new one's settings.</summary>
    [Fact]
    public void AMachineAskedForWhereOneStands_LeavesThatOneAlone()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var first = Edit(Save, Add(planet, latitude, longitude) with { Recipe = "Gear" });
        var had = Machines(Save, planet).Select(b => b.Id).ToHashSet();
        var standing = Machines(first.Path, planet).Single(b => !had.Contains(b.Id));

        var second = Edit(first.Path, Add(planet, standing.Latitude, standing.Longitude));

        var machines = Machines(second.Path, planet);
        Assert.Equal(had.Count + 2, machines.Count);
        Assert.Equal("Gear", machines.Single(b => b.Id == standing.Id).Recipe);
    }

    [Fact]
    public void APlayerMovedToAPlanetNobodyBuiltOn_LeavesItsGroundToWhatIsBuiltNext()
    {
        var (planet, alone) = OnTheFirstPlanetThatTakes(new SaveEdit { Kind = SaveEditKind.Add, Latitude = 10, Longitude = 20, Within = 100, Item = "Assembling Machine Mk.I" });

        var moved = Edit(Save, new SaveEdit { Kind = SaveEditKind.Move, Planet = planet }, Add(planet, 10, 20) with { Within = 100 });

        Assert.Equal(Levelled(alone.Path), Levelled(moved.Path));

        byte[] Levelled(string path)
        {
            var copy = SaveCopy.Open(Reader, path);
            var end = copy.Map.Find(SavePartKind.StaticHash, planet).Start;
            var start = copy.Map.PlanetEnds[^2];
            using var file = File.OpenRead(path);
            file.Position = start;
            var bytes = new byte[end - start];
            file.ReadExactly(bytes);
            return bytes;
        }
    }

    [Fact]
    public void ABlueprint_IsPutUpInFull()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var text = File.ReadAllText(Path.Combine(Machine.Settings.RepoBlueprints, "library", "Assembler 12 mk3.txt"));
        var blueprint = Core.Blueprints.BlueprintCodec.Parse(text);

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Add, Planet = planet, Latitude = latitude, Longitude = longitude, Within = 150, Blueprint = text });

        var more = _inspector.Save(edited.Path).Planets.Single(p => p.Planet == planet).Buildings - _inspector.Save(Save).Planets.Single(p => p.Planet == planet).Buildings;
        Assert.Equal(blueprint.Buildings.Count, more);
    }

    [Fact]
    public void APlanetNobodyBuiltOn_GetsItsFactoryWithTheFirstBuilding()
    {
        var (planet, edited) = OnTheFirstPlanetThatTakes(new SaveEdit { Kind = SaveEditKind.Add, Latitude = 10, Longitude = 20, Within = 100, Item = "Wind Turbine" });

        Assert.DoesNotContain(planet, Planets(Save));
        Assert.Equal("Wind Turbine", Assert.Single(_inspector.Buildings(edited.Path, planet, null, null)).Building);
        Assert.Equal(_inspector.Save(Save).Planets.Count + 1, _inspector.Save(edited.Path).Planets.Count);
    }

    [Fact]
    public void AnOrbitalCollector_IsPutOverAGasGiant()
    {
        var (planet, edited) = OnTheFirstPlanetThatTakes(new SaveEdit { Kind = SaveEditKind.Add, Latitude = 0, Longitude = 20, Item = "Orbital Collector" });

        var collector = Assert.Single(_inspector.Buildings(edited.Path, planet, Data.FindItem("Orbital Collector").Id, null));
        Assert.Equal(0, collector.Latitude, 0.1);
    }

    /// <summary>Its ships and those bound for it are other planets' business too.</summary>
    [Fact]
    public void AnInterstellarStation_IsTakenDown()
    {
        var kind = Data.FindItem("Interstellar Logistics Station").Id;
        var (planet, station) = Planets(Save)
            .SelectMany(p => _inspector.Buildings(Save, p, kind, null).Select(b => (p, b.Id)))
            .First();

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [station], Discard = true });

        Assert.DoesNotContain(_inspector.Buildings(edited.Path, planet, kind, null), b => b.Id == station);
    }

    /// <summary>A server that stays running mustn't keep Steam from updating the game.</summary>
    [Fact]
    public void TheGamesFiles_AreFreeOnceAnEditIsMade()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        Edit(Save, Add(planet, latitude, longitude));

        var data = Path.Combine(Machine.Settings.Install, "DSPGAME_Data");
        var files = Directory.EnumerateFiles(data).Concat(Directory.EnumerateFiles(Path.Combine(data, "Managed"))).ToList();

        Assert.NotEmpty(files);
        Assert.All(files, file => File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None).Dispose());
    }

    [Fact]
    public void EditsOfBothSorts_AreMadeInOrder()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);

        var edited = Edit(
            Save,
            new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 1_000_000 },
            Add(planet, latitude, longitude),
            new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 5_000 });

        Assert.Equal(5_000, _inspector.Save(edited.Path).Soil);
        Assert.Equal(Machines(Save, planet).Count + 1, Machines(edited.Path, planet).Count);
        Assert.Single(Directory.EnumerateFiles(_folder));
    }

    [Fact]
    public void WhatTheGameWouldNotDo_IsRefusedByNameAndLeavesNoFile()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var standing = _inspector.Buildings(Save, planet, null, null).First(b => b.Slots > 0);

        Refused("Collide", Add(planet, standing.Latitude + 0.6, standing.Longitude) with { Within = 0 });
        Refused("999999", new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [999999] });
        Refused("at least one building", new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [] });
        Refused("stands at", new SaveEdit { Kind = SaveEditKind.Move, Planet = planet, Latitude = standing.Latitude, Longitude = standing.Longitude });
        Refused("runs", Add(planet, 0, 0) with { Recipe = "Iron Ingot" });
        Refused("quarter turns", new SaveEdit { Kind = SaveEditKind.Add, Planet = planet, Latitude = 0, Longitude = 0, Blueprint = "BLUEPRINT:", Turns = 4 });
        Refused("latitude", new SaveEdit { Kind = SaveEditKind.Add, Planet = planet, Longitude = 0, Item = "Assembling Machine Mk.I" });
    }

    private static SaveEdit Add(int planet, double latitude, double longitude)
    {
        return new SaveEdit { Kind = SaveEditKind.Add, Planet = planet, Latitude = latitude, Longitude = longitude, Within = 60, Item = "Assembling Machine Mk.I" };
    }

    private (int Planet, EditedSave Edited) OnTheFirstPlanetThatTakes(SaveEdit edit)
    {
        const int Stars = 5;
        const int PlanetsEach = 5;
        var built = Planets(Save).ToHashSet();
        foreach (var planet in Enumerable.Range(1, Stars).SelectMany(star => Enumerable.Range(1, PlanetsEach).Select(n => (star * 100) + n)).Where(p => !built.Contains(p)))
        {
            try
            {
                return (planet, Edit(Save, edit with { Planet = planet }));
            }
            catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException)
            {
                output.WriteLine($"{planet}: {e.Message}");
            }
        }
        throw new InvalidOperationException($"No planet nobody built on takes {edit.Item}");
    }

    private void Refused(string because, SaveEdit edit)
    {
        var error = Assert.ThrowsAny<Exception>(() => _editor.Apply(Save, Path.Combine(_folder, "refused.dsv"), [edit]));
        output.WriteLine(error.Message);
        Assert.Contains(because, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.EnumerateFiles(_folder));
    }

    /// <summary>Makes the edits, and has the game's code read the copy to its last byte.</summary>
    private EditedSave Edit(string source, params SaveEdit[] edits)
    {
        var edited = _editor.Apply(source, Path.Combine(_folder, $"{Guid.NewGuid():N}.dsv"), edits);
        foreach (var change in edited.Changes)
        {
            output.WriteLine($"{change.Where}: {change.What} {change.Old} -> {change.New}");
        }
        Assert.NotEmpty(edited.Changes);
        Assert.True(SaveHeaderReader.Read(edited.Path).Complete);
        var again = Path.Combine(_folder, "read-by-the-game.dsv");
        GameCode.For(Machine.Settings.Install).Rewrite(edited.Path, again, []);
        File.Delete(again);
        return edited;
    }

    private static IEnumerable<int> Planets(string path)
    {
        return Reader.Read(path, withFactories: true).Built!.Select(f => f.PlanetId);
    }

    private IReadOnlyList<BuildingView> Machines(string path, int planet)
    {
        return _inspector.Buildings(path, planet, Data.FindItem("Assembling Machine Mk.I").Id, null);
    }

    /// <summary>A place on the planet's grid far from every building.</summary>
    private (double Latitude, double Longitude) FreePlace(int planet)
    {
        var standing = _inspector.Buildings(Save, planet, null, null);
        var places = from latitude in Enumerable.Range(-4, 9)
                     from longitude in Enumerable.Range(-17, 35)
                     select (Latitude: latitude * 5.0, Longitude: longitude * 10.0);
        return places.MaxBy(p => standing.Min(b => Math.Abs(b.Latitude - p.Latitude) + Math.Min(Math.Abs(b.Longitude - p.Longitude), 360 - Math.Abs(b.Longitude - p.Longitude))));
    }
}
