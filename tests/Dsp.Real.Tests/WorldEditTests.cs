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

    [Fact]
    public void WhatAPlanTakesAndABuildingGivesBack_IsTold()
    {
        const string Machine = "Assembling Machine Mk.I";
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var had = Machines(Save, planet).Select(b => b.Id).ToHashSet();
        var carrying = Edit(Save, new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = Machine, Amount = 5 });

        var planned = Edit(carrying.Path, Add(planet, latitude, longitude) with { Planned = true });
        Assert.Equal(4, _inspector.Save(planned.Path).Inventory[Machine]);

        var added = Edit(carrying.Path, Add(planet, latitude, longitude));
        var building = Assert.Single(Machines(added.Path, planet), b => !had.Contains(b.Id));
        var removed = Edit(added.Path, new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [building.Id] });
        Assert.Equal(6, _inspector.Save(removed.Path).Inventory[Machine]);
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

    /// <summary>A wind turbine carries the power it makes, as towers do.</summary>
    [Fact]
    public void WhatStandsWithoutPowerAfterARemoval_IsNamed()
    {
        var (planet, first) = OnTheFirstPlanetThatTakes(new SaveEdit { Kind = SaveEditKind.Add, Latitude = 10, Longitude = 20, Within = 100, Item = "Wind Turbine" });
        var turbine = _inspector.Buildings(first.Path, planet, null, null).Single();
        var built = Edit(first.Path, Add(planet, turbine.Latitude, turbine.Longitude + 2) with { Within = 10 });
        var machine = Assert.Single(Machines(built.Path, planet)).Id;

        var removed = Edit(built.Path, new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [turbine.Id], Discard = true });

        var cutOff = Assert.Single(removed.Changes, c => c.What == "left without power");
        Assert.Contains("Assembling Machine Mk.I", cutOff.Where, StringComparison.Ordinal);
        Assert.Contains(machine.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Text.Json.JsonSerializer.Serialize(cutOff.New), StringComparison.Ordinal);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatThePlayerHoldsInHand_StaysThere(bool planned)
    {
        const int Held = 20;
        var item = Data.FindItem("Assembling Machine Mk.I").Id;
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var holding = Changed(Save, copy =>
        {
            var player = copy.Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
            (player.HandItem, player.HandCount, player.HandPoints) = (item, Held, 0);
        });

        var edited = Edit(holding, Add(planet, latitude, longitude) with { Planned = planned });

        var after = SaveCopy.Open(Reader, edited.Path).Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        Assert.Equal((item, Held), (after.HandItem, after.HandCount));
    }

    /// <summary>The game levels the ground under what drones finished while the player was away when they come back, not before.</summary>
    [Fact]
    public void ThePlayer_MovesToAPlanetWhereDronesBuiltMeanwhile()
    {
        var planet = Planets(Save).First(p => p != _inspector.Save(Save).Player!.Planet && _inspector.Buildings(Save, p, null, null).Count > 0);
        var id = _inspector.Buildings(Save, planet, null, null)[0].Id;
        var unlevelled = Changed(Save, copy => copy.Part<EntitiesPart>(SavePartKind.Entities, planet).EntityAt(id)!.State = 0);

        var edited = Edit(unlevelled, new SaveEdit { Kind = SaveEditKind.Move, Planet = planet });

        Assert.Single(edited.PartsChanged);
        Assert.Equal(0, SaveCopy.Open(Reader, edited.Path).Part<EntitiesPart>(SavePartKind.Entities, planet).EntityAt(id)!.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlanOnTopOfABuilding_GoesWithIt(bool discard)
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var depot = Add(planet, latitude, longitude) with { Item = "Depot Mk.I" };
        var depots = Data.FindItem("Depot Mk.I").Id;
        var had = _inspector.Buildings(Save, planet, depots, null).Select(b => b.Id).ToHashSet();
        var plansBefore = PlansOn(Save, planet);
        var both = Edit(Save, depot, depot with { Planned = true });
        var standing = _inspector.Buildings(both.Path, planet, depots, null).Single(b => !had.Contains(b.Id)).Id;
        var plan = PlansOn(both.Path, planet).Except(plansBefore).Single();
        var stacked = Changed(both.Path, copy =>
        {
            var part = copy.Part<EntitiesPart>(SavePartKind.Entities, planet);
            part.EntityAt(standing)!.Connections[EntitiesPart.AboveSlot] = new Connection(plan, true, EntitiesPart.BelowSlot, false).Pack();
            part.PlanAt(plan)!.Connections[EntitiesPart.BelowSlot] = new Connection(standing, false, EntitiesPart.AboveSlot, true).Pack();
        });

        var removed = Edit(stacked, new SaveEdit { Kind = SaveEditKind.Remove, Planet = planet, BuildingIds = [standing], Discard = discard });

        Assert.Equal(plansBefore, PlansOn(removed.Path, planet));
        Assert.DoesNotContain(_inspector.Buildings(removed.Path, planet, depots, null), b => b.Id == standing);
    }

    [Fact]
    public void ABlueprintWhoseOwnBuildingsCollide_IsRefused()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var text = File.ReadAllText(Path.Combine(Machine.Settings.RepoBlueprints, "library", "Assembler 12 mk3.txt"));

        Refused("Collide", Two(1));
        Assert.NotEmpty(Edit(Save, Two(5)).Changes);

        // Two machines side by side, some squares apart; each is three squares wide.
        SaveEdit Two(int apart)
        {
            var blueprint = Core.Blueprints.BlueprintCodec.Parse(text);
            var item = Data.FindItem("Assembling Machine Mk.II").Id;
            var machines = blueprint.Buildings.Where(b => b.ItemId == item).Take(2).ToList();
            for (var i = 0; i < machines.Count; i++)
            {
                (machines[i].Index, machines[i].X, machines[i].X2) = (i, 2 + (i * apart), 2 + (i * apart));
                (machines[i].Y, machines[i].Y2, machines[i].Z, machines[i].Z2) = (2, 2, 0, 0);
            }
            blueprint.Buildings = machines;
            return new SaveEdit { Kind = SaveEditKind.Add, Planet = planet, Latitude = latitude, Longitude = longitude, Within = 20, Blueprint = Core.Blueprints.BlueprintCodec.Write(blueprint) };
        }
    }

    [Fact]
    public void ASaveWithADestroyedMecha_TakesABuildingAndKeepsThePlayerWhereTheyAre()
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var destroyed = Changed(Save, copy => copy.Part<PlayerPlacePart>(SavePartKind.PlayerPlace).Alive = false);

        var edited = Edit(destroyed, Add(planet, latitude, longitude));

        var place = SaveCopy.Open(Reader, edited.Path).Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        Assert.False(place.Alive);
        Assert.Equal(SaveCopy.Open(Reader, Save).Part<PlayerPlacePart>(SavePartKind.PlayerPlace).Position, place.Position);
        var refused = Assert.Throws<InvalidOperationException>(() => Edit(destroyed, new SaveEdit { Kind = SaveEditKind.Move, Planet = planet }));
        Assert.Contains("mecha is destroyed", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>The game closes the gap a vein group leaves when it runs out, so the numbers after it change under the edits still to come.</summary>
    [Fact]
    public void AVeinGroupNamedAfterAnEditTheGameMakes_IsStillTheSameOne()
    {
        const int Amount = 12_345;
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var groups = _inspector.Veins(Save, planet);
        var (gone, wanted) = (groups[0], groups[^1]);
        var withGap = Changed(Save, copy =>
        {
            foreach (var vein in copy.Part<VeinsPart>(SavePartKind.Veins, planet).Records.Where(v => v.Group == gone.VeinGroup))
            {
                vein.Id = 0;
            }
        });

        var edited = Edit(withGap, Add(planet, latitude, longitude), new SaveEdit { Kind = SaveEditKind.Veins, Planet = planet, VeinGroup = wanted.VeinGroup, Amount = Amount });

        var after = _inspector.Veins(edited.Path, planet);
        var changed = Assert.Single(after, v => v.Latitude == wanted.Latitude && v.Longitude == wanted.Longitude);
        Assert.NotEqual(wanted.VeinGroup, changed.VeinGroup);
        Assert.Equal(Amount, changed.Amount);
        Assert.Equal(groups.Count - 1, after.Count);
        Assert.Equal(groups.Skip(1).SkipLast(1).Select(v => v.Amount), after.SkipLast(1).Select(v => v.Amount));
        var refused = Assert.Throws<KeyNotFoundException>(() => Edit(withGap, Add(planet, latitude, longitude), new SaveEdit { Kind = SaveEditKind.Veins, Planet = planet, VeinGroup = gone.VeinGroup, Amount = Amount }));
        Assert.Contains($"no vein group {gone.VeinGroup}", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("research", "the research as")]
    [InlineData("recipe", "recipe ")]
    [InlineData("veins", "the veins of")]
    [InlineData("building", "how much is built")]
    public void WhatTheGamesCodeLoses_KeepsTheCopyFromBeingWritten(string lost, string named)
    {
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var turbine = _inspector.Buildings(Save, planet, Data.FindItem("Wind Turbine").Id, null)[0].Id;
        var done = SaveCopy.Open(Reader, Save).Part<HistoryPart>(SavePartKind.History).Research.First(r => r.Id != 0 && r.Unlocked).Id;
        var editor = new SaveEditor(Reader, Data, () => new Forgetful(GameCode.For(Machine.Settings.Install), copy =>
        {
            switch (lost)
            {
                case "research":
                    copy.Part<HistoryPart>(SavePartKind.History).Research.RemoveAll(r => r.Id == done);
                    break;
                case "recipe":
                    var history = copy.Part<HistoryPart>(SavePartKind.History);
                    history.Recipes = history.Recipes[1..];
                    break;
                case "veins":
                    copy.Part<VeinsPart>(SavePartKind.Veins, planet).Records.First(v => v.Id != 0).Amount--;
                    break;
                default:
                    copy.Part<EntitiesPart>(SavePartKind.Entities, planet).EntityAt(turbine)!.Id = 0;
                    break;
            }
        }));

        var error = Assert.Throws<InvalidOperationException>(() => editor.Apply(Save, Path.Combine(_folder, "lost.dsv"), [Add(planet, latitude, longitude)]));

        output.WriteLine(error.Message);
        Assert.Contains("doesn't give back", error.Message, StringComparison.Ordinal);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(_folder));
    }

    /// <summary>The game's code, but every save it writes has lost something.</summary>
    private sealed class Forgetful(IGameCode game, Action<SaveCopy> lose) : IGameCode
    {
        public IReadOnlyList<SaveChange> Rewrite(string source, string target, IReadOnlyList<GameEdit> edits)
        {
            var whole = target + ".whole";
            var changes = game.Rewrite(source, whole, edits);
            var copy = SaveCopy.Open(Reader, whole);
            lose(copy);
            copy.Write(target);
            File.Delete(whole);
            return changes;
        }
    }

    [Fact]
    public void ABeltThatIsJoined_KeepsItsLabel()
    {
        const int Copper = 1104;
        var planet = _inspector.Save(Save).Player!.Planet;
        var (latitude, longitude) = FreePlace(planet);
        var library = Core.Blueprints.BlueprintCodec.Parse(File.ReadAllText(Path.Combine(Machine.Settings.RepoBlueprints, "library", "Assembler 12 mk3.txt")));
        var belt = library.Buildings.First(b => b.ItemId is > 2000 and < 2010).ItemId;
        library.Buildings = [.. library.Buildings.Where(b => b.ItemId == belt).Take(3)];
        for (var i = 0; i < 3; i++)
        {
            var b = library.Buildings[i];
            (b.Index, b.X, b.X2, b.Y, b.Y2, b.Z, b.Z2) = (i, i, i, 0, 0, 0, 0);
            (b.InputObjIndex, b.OutputObjIndex, b.OutputToSlot) = (-1, i < 2 ? i + 1 : -1, 1);
            b.Parameters = i == 2 ? [Copper, 7] : [];
        }
        (library.DragBoxSizeX, library.DragBoxSizeY, library.CursorOffsetX, library.CursorOffsetY) = (3, 1, 1, 0);
        (library.Areas[0].Width, library.Areas[0].Height) = (3, 1);
        var labelled = Core.Blueprints.BlueprintCodec.Write(library);
        library.Buildings[2].Parameters = [];
        var bare = Core.Blueprints.BlueprintCodec.Write(library);
        var had = Belts(Save);

        var first = Edit(Save, Line(labelled, latitude, longitude) with { Within = 60 });
        var end = Assert.Single(Belts(first.Path).ExceptBy(had.Select(b => b.Id), b => b.Id), b => Sign(first.Path, b.Id).Icon == Copper);
        var second = Edit(first.Path, Line(bare, end.Latitude, end.Longitude));

        Assert.Contains(second.Changes, c => c.What == "joined");
        Assert.Equal(had.Count + 5, Belts(second.Path).Count);
        Assert.Equal(7, Label(first.Path).Number);
        Assert.Equal(Label(first.Path), Label(second.Path));

        SaveEdit Line(string text, double at, double along)
        {
            return new SaveEdit { Kind = SaveEditKind.Add, Planet = planet, Latitude = at, Longitude = along, Blueprint = text };
        }

        IReadOnlyList<BuildingView> Belts(string path)
        {
            return _inspector.Buildings(path, planet, belt, null);
        }

        EntitySign Sign(string path, int id)
        {
            return SaveCopy.Open(Reader, path).Part<EntitiesPart>(SavePartKind.Entities, planet).EntityAt(id)!.Sign;
        }

        (int Icon, byte Kind, float Number) Label(string path)
        {
            var sign = Sign(path, end.Id);
            return (sign.Icon, sign.IconKind, sign.Number);
        }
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
        AssertTellsWhatWasTakenOrGiven(edited, _inspector.Save(source), _inspector.Save(edited.Path));
        Assert.True(SaveHeaderReader.Read(edited.Path).Complete);
        var again = Path.Combine(_folder, "read-by-the-game.dsv");
        GameCode.For(Machine.Settings.Install).Rewrite(edited.Path, again, []);
        File.Delete(again);
        return edited;
    }

    private static void AssertTellsWhatWasTakenOrGiven(EditedSave edited, SaveView before, SaveView after)
    {
        foreach (var item in before.Inventory.Keys.Union(after.Inventory.Keys))
        {
            Told("inventory", item, before.Inventory.GetValueOrDefault(item), after.Inventory.GetValueOrDefault(item));
        }
        Told("player", "Soil Pile", before.Soil, after.Soil);

        void Told(string where, string what, long old, long now)
        {
            if (old != now)
            {
                var last = edited.Changes.LastOrDefault(c => c.Where == where && c.What.StartsWith(what, StringComparison.Ordinal));
                Assert.True(last is not null, $"The edit doesn't tell that {what} went from {old} to {now}");
                Assert.Equal(now, Convert.ToInt64(last.New, System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    /// <summary>A copy of a save with something in it no edit makes.</summary>
    private string Changed(string source, Action<SaveCopy> change)
    {
        var copy = SaveCopy.Open(Reader, source);
        change(copy);
        var path = Path.Combine(_folder, $"{Guid.NewGuid():N}.dsv");
        copy.Write(path);
        return path;
    }

    private static List<int> PlansOn(string path, int planet)
    {
        return [.. SaveCopy.Open(Reader, path).Part<EntitiesPart>(SavePartKind.Entities, planet).Plans.Where(p => p.Id != 0).Select(p => p.Id)];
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
