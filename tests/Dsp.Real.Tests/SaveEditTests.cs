using System.Globalization;
using Dsp.Core.Game;
using Dsp.Core.Saves;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>
/// Each kind of edit made on a save of this machine and written to a new file, which is then read
/// back: what was asked for is there, and putting it back as it was gives the first save's own bytes.
/// </summary>
public class SaveEditTests(ITestOutputHelper output) : IDisposable
{
    private static readonly GameData Data = Machine.Fresh;
    private static readonly SaveProgressReader Reader = SaveProgressReader.For(Machine.Settings.Install, Data);

    private readonly SaveEditor _editor = new(Reader, Data, Machine.NoGameCode);
    private readonly SaveInspector _inspector = new(Reader, Data);
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Machine.Settings.EditedSaves, $"test-{Guid.NewGuid():N}")).FullName;

    private static string Save => Machine.SaveWithEveryKind;

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Items_SetInTheInventory_AreThere()
    {
        var had = Carried(Save, "Iron Ingot");
        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "Iron Ingot", Amount = had + 150 });

        Assert.Equal(had + 150, Carried(edited.Path, "Iron Ingot"));
        Assert.Equal(had + 150, Reader.Read(edited.Path, withFactories: true).Carried![1101] - LogisticsCount(edited.Path, "Iron Ingot"));
        Assert.Equal(["Inventory"], edited.PartsChanged);
    }

    [Fact]
    public void Soil_IsSet()
    {
        var had = _inspector.Save(Save).Soil;
        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 123_456 });

        Assert.Equal(123_456, _inspector.Save(edited.Path).Soil);
        AssertPutBack(edited, new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = had });
    }

    [Fact]
    public void Items_SetInABoxATankAndAStation_AreThere()
    {
        var (planet, box) = Find(b => b.Slots is not null && b.BlockedSlots == 0 && b.Holds!.Count == 1);
        var (tankPlanet, tank) = Find(b => b.Building == "Storage Tank" && b.Holds!.Count == 1);
        var (stationPlanet, station) = Find(b => b.StationSlots?.Any(s => s.Item != "none" && s.Count > 1) == true);
        var boxItem = box.Holds!.Single();
        var fluid = tank.Holds!.Single();
        var slot = station.StationSlots!.First(s => s.Item != "none" && s.Count > 1);

        var edited = Edit(
            Save,
            new SaveEdit { Kind = SaveEditKind.Items, Planet = planet, BuildingId = box.Id, Item = boxItem.Key, Amount = 1 },
            new SaveEdit { Kind = SaveEditKind.Items, Planet = tankPlanet, BuildingId = tank.Id, Item = fluid.Key, Amount = 0 },
            new SaveEdit { Kind = SaveEditKind.Items, Planet = stationPlanet, BuildingId = station.Id, Item = slot.Item, Amount = 1 });

        Assert.Equal(1, Building(edited.Path, planet, box.Id).Holds![boxItem.Key]);
        Assert.Empty(Building(edited.Path, tankPlanet, tank.Id).Holds!);
        Assert.Equal(1, Building(edited.Path, stationPlanet, station.Id).StationSlots![slot.Slot - 1].Count);
        Assert.Contains(edited.Changes, c => Equals(c.Old, boxItem.Value) && Equals(c.New, 1L));
    }

    [Fact]
    public void Research_IsDoneWithItsRecipesAndLeavesTheQueue()
    {
        var progress = Reader.Read(Save);
        var tech = NextResearch(progress, t => t.UnlockRecipes.Count > 0 && t.Awards.Count == 0);

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Research, Research = tech.Id.ToString(CultureInfo.InvariantCulture) });

        var after = Reader.Read(edited.Path);
        Assert.True(after.Research[tech.Id].Unlocked);
        Assert.All(tech.UnlockRecipes, r => Assert.Contains(r, after.RecipesUnlocked));
        Assert.DoesNotContain(_inspector.Save(edited.Path).Queue, q => q.Id == tech.Id);
        output.WriteLine(string.Join(Environment.NewLine, edited.Changes));
    }

    [Fact]
    public void ResearchWithoutLevels_IsDoneByLevelOne()
    {
        var tech = NextResearch(Reader.Read(Save), t => t.MaxLevel == 0 && t.Awards.Count == 0);

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Research, Research = tech.Name, Level = 1 });

        Assert.True(Reader.Read(edited.Path).Research[tech.Id].Unlocked);
    }

    [Fact]
    public void APausedQueue_StaysPaused()
    {
        var copy = SaveCopy.Open(Reader, Save);
        var history = copy.Part<HistoryPart>(SavePartKind.History);
        var tech = NextResearch(copy.Progress, _ => true).Id;
        history.Queue[0] = tech;
        history.CurrentResearch = 0;

        _editor.Change(copy, [new SaveEdit { Kind = SaveEditKind.Queue, Queue = [tech.ToString(CultureInfo.InvariantCulture)] }]);

        Assert.Equal((tech, 0), (history.Queue[0], history.CurrentResearch));
    }

    [Fact]
    public void StoppingResearch_LeavesALabThatMakesMatricesAlone()
    {
        var (path, planet, lab) = FindAnywhere(b => b.Researching == false && b.Recipe != "none");
        var copy = SaveCopy.Open(Reader, path);
        var before = SaveFields.Write(copy.Part<LabsPart>(SavePartKind.Labs, planet), copy.Map.Find(SavePartKind.Labs, planet));

        var changes = _editor.Change(copy, [new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = lab.Id, Researching = false }]);

        Assert.Empty(changes);
        Assert.Equal(before, SaveFields.Write(copy.Part<LabsPart>(SavePartKind.Labs, planet), copy.Map.Find(SavePartKind.Labs, planet)));
    }

    [Fact]
    public void AStationSlotsLimitOfNothing_StaysWhenSomethingElseIsSet()
    {
        var (planet, station) = Find(b => b.StationSlots?.Any(s => s.Item != "none" && s.Local == "storage") == true);
        var slot = station.StationSlots!.First(s => s.Item != "none" && s.Local == "storage").Slot;

        var edited = Edit(
            Save,
            new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = station.Id, Slot = slot, Limit = 0 },
            new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = station.Id, Slot = slot, Local = "demand" });

        var after = Building(edited.Path, planet, station.Id).StationSlots![slot - 1];
        Assert.Equal((0, "demand"), (after.Limit, after.Local));
    }

    [Fact]
    public void TheQueue_IsSetInOrder()
    {
        var progress = Reader.Read(Save);
        var first = NextResearch(progress, _ => true);
        var had = _inspector.Save(Save).Queue;

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Queue, Queue = [first.Id.ToString(CultureInfo.InvariantCulture)] });

        Assert.Equal([first.Id], _inspector.Save(edited.Path).Queue.Select(q => q.Id));
        AssertPutBack(edited, new SaveEdit { Kind = SaveEditKind.Queue, Queue = [.. had.Select(q => q.Research)] });
    }

    [Fact]
    public void AVeinGroup_HoldsWhatItIsSetTo()
    {
        var planet = Planets(Save).First();
        var group = _inspector.Veins(Save, planet).First(g => g.OilPerSecond is null && g.Veins > 3);

        var edited = Edit(Save, new SaveEdit { Kind = SaveEditKind.Veins, Planet = planet, VeinGroup = group.VeinGroup, Amount = 1_000_003 });

        var after = _inspector.Veins(edited.Path, planet);
        Assert.Equal(group with { Amount = 1_000_003 }, after.Single(g => g.VeinGroup == group.VeinGroup));
        Assert.Equal(_inspector.Veins(Save, planet).Where(g => g.VeinGroup != group.VeinGroup), after.Where(g => g.VeinGroup != group.VeinGroup));
        Assert.Equal([$"Veins of planet {planet}"], edited.PartsChanged);
    }

    [Fact]
    public void AMachinesRecipe_ChangesAndItsContentsComeBack()
    {
        var progress = Reader.Read(Save);
        var (planet, machine) = Find(b => b.Building.StartsWith("Assembling Machine", StringComparison.Ordinal) && b.Holds?.Count > 0);
        var recipe = Data.Recipes.First(r => r.Type == RecipeType.Assemble && progress.RecipesUnlocked.Contains(r.Id) && r.Name != machine.Recipe);
        var makeRoom = EmptyInventory();

        var edited = Edit(Save, [.. makeRoom, new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = machine.Id, Recipe = recipe.Name }]);

        var after = Building(edited.Path, planet, machine.Id);
        Assert.Equal(recipe.Name, after.Recipe);
        Assert.Empty(after.Holds!);
        var carried = _inspector.Save(edited.Path).Inventory;
        Assert.All(machine.Holds!, held => Assert.True(carried[held.Key] >= held.Value, held.Key));
        Assert.Equal(recipe.Id, Reader.Read(edited.Path, withFactories: true).Built!.Single(f => f.PlanetId == planet).Machines.Select(m => m.RecipeId).FirstOrDefault(id => id == recipe.Id));
    }

    [Fact]
    public void ALabsWork_ChangesInTheWholeStack()
    {
        var progress = Reader.Read(Save);
        var matrix = Data.Recipes.First(r => r.Type == RecipeType.Research && progress.RecipesUnlocked.Contains(r.Id));
        var (planet, lab) = Find(b => b.Researching == true);

        var edited = Edit(Save, [.. EmptyInventory(), new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = lab.Id, Recipe = matrix.Name }]);
        var back = Edit(edited.Path, [.. EmptyInventory(), new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = lab.Id, Researching = true }]);

        Assert.Equal(matrix.Name, Building(edited.Path, planet, lab.Id).Recipe);
        Assert.True(Building(back.Path, planet, lab.Id).Researching);
        Assert.Equal(
            edited.Changes.Count(c => c.What == "makes"),
            back.Changes.Count(c => c.What == "makes"));
        output.WriteLine($"{edited.Changes.Count(c => c.What == "makes")} labs in the stack");
    }

    [Fact]
    public void ASortersFilter_ABoxsBlockedSlotsAndAStationsSlot_AreSetAndCanBePutBack()
    {
        var (sorterPlanet, sorter) = Find(b => b.Building.StartsWith("Sorter", StringComparison.Ordinal) && b.Filter == "none");
        var (boxPlanet, box) = Find(b => b.Slots > 2 && b.BlockedSlots == 0);
        var (stationPlanet, station) = Find(b => b.StationSlots?.Any(s => s.Item != "none" && s.Limit >= 1000) == true);
        var slot = station.StationSlots!.First(s => s.Item != "none" && s.Limit >= 1000);
        SaveEdit Filter(string item) => new() { Kind = SaveEditKind.Building, Planet = sorterPlanet, BuildingId = sorter.Id, Filter = item };
        SaveEdit Blocked(int slots) => new() { Kind = SaveEditKind.Building, Planet = boxPlanet, BuildingId = box.Id, BlockedSlots = slots };
        SaveEdit Slot(int limit, string local) => new() { Kind = SaveEditKind.Building, Planet = stationPlanet, BuildingId = station.Id, Slot = slot.Slot, Limit = limit, Local = local };

        var edited = Edit(Save, Filter("Copper Ingot"), Blocked(2), Slot(900, slot.Local == "supply" ? "demand" : "supply"));

        Assert.Equal("Copper Ingot", Building(edited.Path, sorterPlanet, sorter.Id).Filter);
        Assert.Equal(2, Building(edited.Path, boxPlanet, box.Id).BlockedSlots);
        Assert.Equal(900, Building(edited.Path, stationPlanet, station.Id).StationSlots![slot.Slot - 1].Limit);
        AssertPutBack(edited, Filter("none"), Blocked(0), Slot(slot.Limit, slot.Local));
    }

    [Fact]
    public void ASplittersFilterAndWhatSprayedInputsDo_AreSetAndCanBePutBack()
    {
        var recipes = Data.Recipes.Where(r => r.ExtraProducts).Select(r => r.Name).ToHashSet();
        var (path, planet, splitter) = FindAnywhere(b => b.Building == "Splitter" && b.Filter != "none");
        var (machinePlanet, machine) = Find(b => b.Recipe is not null && b.Researching is null && recipes.Contains(b.Recipe));
        SaveEdit Filter(string item) => new() { Kind = SaveEditKind.Building, Planet = planet, BuildingId = splitter.Id, Filter = item };
        SaveEdit Spray(bool speedUp) => new() { Kind = SaveEditKind.Building, Planet = machinePlanet, BuildingId = machine.Id, SpeedUp = speedUp };

        var filtered = Edit(path, Filter("none"));
        var sprayed = Edit(Save, Spray(!machine.SpeedUp!.Value));

        Assert.Equal("none", Building(filtered.Path, planet, splitter.Id).Filter);
        Assert.Equal(!machine.SpeedUp, Building(sprayed.Path, machinePlanet, machine.Id).SpeedUp);
        AssertPutBack(path, filtered, Filter(splitter.Filter!));
        AssertPutBack(sprayed, Spray(machine.SpeedUp!.Value));
    }

    [Fact]
    public void ALogisticsSlot_HoldsWhatItIsSetTo()
    {
        var (path, slot) = SavesBySize()
            .SelectMany(p => _inspector.Save(p).Logistics.Select(s => (p, s)))
            .First(x => x.s.Value > 1);
        SaveEdit Slot(long amount) => new() { Kind = SaveEditKind.Items, Holder = "logistics", Item = slot.Key, Amount = amount };

        var edited = Edit(path, Slot(1));

        Assert.Equal(1, _inspector.Save(edited.Path).Logistics[slot.Key]);
        Assert.Equal(["LogisticsPackage"], edited.PartsChanged);
        var refused = Assert.Throws<InvalidOperationException>(() => _editor.Apply(path, Path.Combine(_folder, "too-many.dsv"), [Slot(10_000_000)]));
        Assert.Contains("at most", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>Each game build writes its own versions of the parts, so each one's saves are edited.</summary>
    [Fact]
    public void ASaveOfEveryGameBuild_TakesTheEdits()
    {
        var oneOfEach = Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv")
            .Select(SaveHeaderReader.Read)
            .Where(h => h.Complete)
            .GroupBy(h => h.GameVersion)
            .Select(g => g.MinBy(h => h.SizeBytes)!);
        foreach (var header in oneOfEach)
        {
            var planet = _inspector.Save(header.Path).Planets.MaxBy(p => p.Buildings)!.Planet;
            var group = _inspector.Veins(header.Path, planet)[0];
            var buildings = _inspector.Buildings(header.Path, planet, null, null);
            var edits = new List<SaveEdit>(EmptyInventory(header.Path))
            {
                new() { Kind = SaveEditKind.Items, Holder = "inventory", Item = "Iron Ingot", Amount = 77 },
                new() { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 88 },
                new() { Kind = SaveEditKind.Veins, Planet = planet, VeinGroup = group.VeinGroup, Amount = 99_999 },
                new() { Kind = SaveEditKind.Research, Research = NextResearch(Reader.Read(header.Path), t => t.Awards.Count == 0).Id.ToString(CultureInfo.InvariantCulture) },
            };
            var machine = buildings.FirstOrDefault(b => b.Recipe is not null and not "none");
            var lab = buildings.FirstOrDefault(b => b.Researching == true);
            foreach (var building in new[] { machine, lab }.OfType<BuildingView>())
            {
                edits.Add(new SaveEdit { Kind = SaveEditKind.Building, Planet = planet, BuildingId = building.Id, Recipe = "none" });
            }

            var edited = Edit(header.Path, [.. edits]);

            var state = _inspector.Save(edited.Path);
            Assert.Equal(88, state.Soil);
            Assert.True(state.Inventory["Iron Ingot"] >= 77);
            Assert.Equal(99_999, _inspector.Veins(edited.Path, planet).Single(g => g.VeinGroup == group.VeinGroup).Amount);
            Assert.All(new[] { machine, lab }.OfType<BuildingView>(), b => Assert.Equal("none", Building(edited.Path, planet, b.Id).Recipe));
            output.WriteLine($"{header.GameVersion} ({header.Name}): {edited.PartsChanged.Count} parts changed, {edited.BytesComparedUnchanged:N0} bytes unchanged{(machine is null ? ", no machine on a recipe" : "")}{(lab is null ? ", no lab researching" : "")}");
        }
    }

    [Fact]
    public void AnEditThatCantBeMade_LeavesNoFile()
    {
        var planet = Planets(Save).First();
        var target = Path.Combine(_folder, "refused.dsv");
        var locked = Data.Techs.First(t => t.Published && Reader.Read(Save).Research.TryGetValue(t.Id, out var s) && !s.Unlocked && t.PreTechs.Any(p => !Reader.Read(Save).Research[p].Unlocked));
        var good = new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 5 };
        SaveEdit[] refused =
        [
            new() { Kind = SaveEditKind.Items, Holder = "inventory", Item = "Iron Ingot", Amount = 100_000_000 },
            new() { Kind = SaveEditKind.Research, Research = locked.Name },
            new() { Kind = SaveEditKind.Veins, Planet = planet, VeinGroup = 9999, Amount = 5 },
            new() { Kind = SaveEditKind.Building, Planet = planet, BuildingId = int.MaxValue, Recipe = "none" },
            new() { Kind = SaveEditKind.Veins, Planet = 999_999, VeinGroup = 1, Amount = 5 },
            new() { Kind = SaveEditKind.Items, Holder = "inventory", Item = "Iron Ingot", Amount = 5, Planet = planet },
            new() { Kind = SaveEditKind.Building, Planet = planet, BuildingId = 1, BlockedSlots = 0, Limit = 100 },
        ];

        foreach (var edit in refused)
        {
            var thrown = Assert.ThrowsAny<Exception>(() => _editor.Apply(Save, target, [good, edit]));
            Assert.True(thrown is InvalidOperationException or ArgumentException or KeyNotFoundException, thrown.ToString());
            output.WriteLine(thrown.Message);
        }

        Assert.Empty(Directory.EnumerateFiles(_folder));
    }

    [Fact]
    public void AnExistingFile_IsNeverWrittenOver()
    {
        var target = Path.Combine(_folder, "taken.dsv");
        File.WriteAllText(target, "kept");

        Assert.Throws<IOException>(() => _editor.Apply(Save, target, [new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = "1099", Amount = 5 }]));

        Assert.Equal("kept", File.ReadAllText(target));
    }

    private EditedSave Edit(string source, params SaveEdit[] edits)
    {
        var edited = _editor.Apply(source, Path.Combine(_folder, $"{Guid.NewGuid():N}.dsv"), edits);
        Assert.NotEmpty(edited.Changes);
        Assert.True(SaveHeaderReader.Read(edited.Path).Complete);
        return edited;
    }

    private void AssertPutBack(EditedSave edited, params SaveEdit[] edits)
    {
        AssertPutBack(Save, edited, edits);
    }

    private void AssertPutBack(string first, EditedSave edited, params SaveEdit[] edits)
    {
        var back = Edit(edited.Path, edits);
        Assert.True(File.ReadAllBytes(first).AsSpan().SequenceEqual(File.ReadAllBytes(back.Path)), "Putting it back doesn't give the first save's bytes");
    }

    private SaveEdit[] EmptyInventory(string? path = null)
    {
        return
        [
            .. _inspector.Save(path ?? Save).Inventory.Keys.Select(item => new SaveEdit { Kind = SaveEditKind.Items, Holder = "inventory", Item = item, Amount = 0 }),
        ];
    }

    private static Tech NextResearch(SaveProgress progress, Func<Tech, bool> wanted)
    {
        return Data.Techs.First(t => t is { Published: true, Obsolete: false }
            && progress.Research.TryGetValue(t.Id, out var state)
            && !state.Unlocked
            && wanted(t)
            && t.PreTechs.Concat(t.PreTechsImplicit).All(p => progress.Research[p].Unlocked));
    }

    private long Carried(string path, string item)
    {
        return _inspector.Save(path).Inventory.GetValueOrDefault(item);
    }

    private long LogisticsCount(string path, string item)
    {
        return _inspector.Save(path).Logistics.GetValueOrDefault(item);
    }

    private static IEnumerable<int> Planets(string path)
    {
        return new SaveInspector(Reader, Data).Save(path).Planets.Where(p => p.Buildings > 0).Select(p => p.Planet);
    }

    private BuildingView Building(string path, int planet, int id)
    {
        return Assert.Single(_inspector.Buildings(path, planet, null, id));
    }

    private static IEnumerable<string> SavesBySize()
    {
        return Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv")
            .Where(p => SaveHeaderReader.Read(p).Complete)
            .OrderBy(p => new FileInfo(p).Length);
    }

    /// <summary>For what the usual save may lack: the first building of the kind in any save, the smallest first.</summary>
    private (string Path, int Planet, BuildingView Building) FindAnywhere(Func<BuildingView, bool> wanted)
    {
        return SavesBySize()
            .SelectMany(path => Planets(path).SelectMany(p => _inspector.Buildings(path, p, null, null).Select(b => (path, p, b))))
            .First(x => wanted(x.b));
    }

    private (int Planet, BuildingView Building) Find(Func<BuildingView, bool> wanted)
    {
        return Planets(Save)
            .SelectMany(p => _inspector.Buildings(Save, p, null, null).Select(b => (p, b)))
            .First(x => wanted(x.b));
    }
}
