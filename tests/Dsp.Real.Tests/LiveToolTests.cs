using System.Text.Json.Nodes;

namespace Dsp.Real.Tests;

/// <summary>
/// The live mod's tools on a save of this machine, with the installed game's own code under them and no window.
/// What needs time to pass in the game (drones, flights, fights) isn't tried here.
/// </summary>
[Collection(LiveSaves.Name)]
public partial class LiveToolTests(LiveSaveFixture save, ITestOutputHelper output) : IClassFixture<LiveSaveFixture>
{
    private const string Depot = "Depot Mk.I";
    private const string Belt = "Conveyor Belt Mk.I";

    [Fact]
    public void ABelt_IsLaidFromPlaceToPlaceAndTurnedRound()
    {
        var (latitude, longitude) = save.Place();

        var laid = Call("belt", new { item = Belt, path = new[] { At(latitude, longitude), At(latitude + 2, longitude + 3) }, instant = true });

        Assert.True(Flag(laid, "accepted"), laid.ToJsonString());
        var built = Ids(laid["built"]);
        Assert.Equal(Number(laid, "pieces"), built.Length);
        var before = Joined(built[1]);
        Call("reverse_belt", new { id = built[1] });
        Assert.Equal(before.Select(j => (j.Other, !j.Out)).Order(), Joined(built[1]).Order());

        (int Other, bool Out)[] Joined(int piece)
        {
            return Call("building", new { id = piece })["connections"]!.AsArray()
                .Select(c => (Number(c!, "other"), c!["direction"]!.GetValue<string>() == "out to"))
                .ToArray();
        }
    }

    [Fact]
    public void ABelt_OntoAStorageBox_IsRefusedByTheGamesOwnCheck()
    {
        var (latitude, longitude) = save.Place();
        var box = save.Build(Depot, latitude, longitude);

        var laid = Call("belt", new { item = Belt, path = new object[] { At(latitude, longitude + 4), new { id = box } }, instant = true });

        Assert.False(Flag(laid, "accepted"));
        Assert.Contains("BeltCannotConnectToBuilding", laid["objections"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ASorter_JoinsAMachineToABoxAndKeepsItsFilter()
    {
        var (latitude, longitude) = save.Place();
        var box = save.Build(Depot, latitude, longitude);
        var machine = save.Build("Assembling Machine Mk.I", latitude + 1.6, longitude);

        var put = Call("sorter", new { item = "Sorter Mk.I", from = box, to = machine, filter = "Iron Ingot", instant = true });

        Assert.True(Flag(put, "accepted"), put.ToJsonString());
        Assert.Contains("Sorter Mk.I", Call("building", new { id = machine })["connections"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Boxes_AreStackedAndASettingIsCopied()
    {
        var (latitude, longitude) = save.Place();
        var box = save.Build(Depot, latitude, longitude);
        var other = save.Build(Depot, latitude, longitude + 4);

        var stack = Ids(Call("put_on", new { item = Depot, id = box, count = 2, instant = true })["built"]);
        Call("box", new { id = box, openSlots = 10 });
        Call("copy_settings", new { from = box, to = new[] { other } });

        Assert.Equal(2, stack.Length);
        Assert.Equal(Call("box", new { id = box })["openSlots"]!.ToJsonString(), Call("box", new { id = other })["openSlots"]!.ToJsonString());
    }

    [Fact]
    public void AMachine_TakesOnlyRecipesItCanMakeAndLosesThemAgain()
    {
        var (latitude, longitude) = save.Place();
        var machine = save.Build("Assembling Machine Mk.I", latitude, longitude);

        Call("set_recipe", new { ids = new[] { machine }, recipe = "Gear" });
        Assert.Contains("Gear", Call("building", new { id = machine }).ToJsonString(), StringComparison.Ordinal);
        save.Game.Refusal("set_recipe", new { ids = new[] { machine }, recipe = "Iron Ingot" });
        Assert.Contains("Gear", Call("building", new { id = machine }).ToJsonString(), StringComparison.Ordinal);
        Call("set_recipe", new { ids = new[] { machine }, recipe = "" });
        Assert.DoesNotContain("\"Gear\"", Call("building", new { id = machine }).ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AStation_KeepsItsSettingsAndRefusesWhatItsWindowDoes()
    {
        var (latitude, longitude) = save.Place();
        var station = save.Build("Interstellar Logistics Station", latitude, longitude);

        Call("give_items", new { item = "Logistics Drone", count = 5 });
        Call("station", new { id = station, name = "Ore", drones = 5, droneRange = 90, vesselLoad = 50 });
        Call("set_station_item", new { id = station, slot = 0, item = "Iron Ore", max = 1000, onPlanet = "Supply", betweenPlanets = "None" });
        var refusal = save.Game.Refusal("station", new { id = station, name = "Coal", chargeMW = 100000 });

        var now = Call("station", new { id = station });
        Assert.Contains("chargeMW", refusal, StringComparison.Ordinal);
        Assert.Equal("Ore", now["name"]!.GetValue<string>());
        Assert.Equal("Iron Ore", now["items"]![0]!["item"]!.GetValue<string>());
        Assert.Equal(5, Number(now["drones"]!, "idle"));
        save.Game.Refusal("set_station_item", new { id = station, slot = 1, item = "Iron Ore", max = 1000, onPlanet = "Supply", betweenPlanets = "None" });
        output.WriteLine(now.ToJsonString());
    }

    [Fact]
    public void AStationsBelt_CarriesTheItemThatIsChosen()
    {
        var (latitude, longitude) = save.Place();
        var station = save.Build("Interstellar Logistics Station", latitude, longitude);
        Call("set_station_item", new { id = station, slot = 0, item = "Iron Ore", max = 1000, onPlanet = "Supply", betweenPlanets = "None" });

        var laid = Call("belt", new { item = Belt, path = new object[] { new { id = station }, At(latitude - 5, longitude) }, takes = "Iron Ore", instant = true });

        Assert.True(Flag(laid, "accepted"), laid.ToJsonString());
        var first = Number(Call("building", new { id = station })["connections"]![0]!, "other");
        Assert.Contains("Iron Ore", Call("station_output", new { id = station, item = "Iron Ore", belt = first }).ToJsonString(), StringComparison.Ordinal);
        save.Game.Refusal("station_output", new { id = station, item = "Coal", belt = first });
    }

    [Fact]
    public void TheGround_GetsItsOwnShapeBackAndFoundationAgain()
    {
        var (latitude, longitude) = save.Place();

        var restored = Call("foundation", new { latitude, longitude, size = 5, restore = true, instant = true });
        var laid = Call("foundation", new { latitude, longitude, size = 5, instant = true });

        Assert.True(Flag(restored, "done"), restored.ToJsonString());
        Assert.True(Flag(laid, "done"), laid.ToJsonString());
        Assert.True(Number(laid, "cells") > 0, laid.ToJsonString());
    }

    [Fact]
    public void ADysonSphere_IsPlannedLookedAtAndTakenApart()
    {
        var layer = Number(Call("dyson_layer", new { inclination = 20, longitude = 40 }), "layer");
        var turned = Call("dyson_layer", new { layer, inclination = 10 });

        var ring = new object[] { new { latitude = 0, longitude = 0 }, new { latitude = 0, longitude = 15 }, new { latitude = 13, longitude = 7 } };
        var planned = Call("dyson_structure", new { layer, nodes = ring, frames = new[] { new[] { -1, -2 }, [-2, -3], [-3, -1] }, fillShells = true });
        output.WriteLine(planned.ToJsonString());
        var code = Call("dyson_blueprint", new { kind = "layer", layer });
        save.Game.Refusal("dyson_layer", new { layer, remove = true });
        Call("dyson_layer", new { layer, remove = true, withStructure = true });

        Assert.Equal(10, turned["inclination"]!.GetValue<double>(), 1);
        Assert.Equal(40, turned["longitude"]!.GetValue<double>(), 1);
        Assert.Contains("DYBP", code.ToJsonString(), StringComparison.Ordinal);
        save.Game.Refusal("dyson_structure", new { layer, nodes = ring });
    }

    [Fact]
    public void ASailOrbit_IsAddedChangedAndRemoved()
    {
        var orbit = Number(Call("swarm_orbit"), "orbit");

        var tilted = Call("swarm_orbit", new { orbit, inclination = 30 });
        // The game would take it away by itself.
        save.Game.Refusal("swarm_orbit", new { orbit, inclination = 40, open = false });
        var kept = Call("swarm_orbit", new { orbit, open = true });
        Call("swarm_orbit", new { orbit, remove = true });

        Assert.Equal(30, tilted["inclination"]!.GetValue<double>(), 1);
        Assert.Equal(30, kept["inclination"]!.GetValue<double>(), 1);
        Assert.True(Flag(kept, "enabled"));
        save.Game.Refusal("swarm_orbit", new { orbit, inclination = 10 });
    }

    /// <summary>The game takes such an orbit away in its next frame, with whatever was changed on it.</summary>
    [Fact]
    public void AClosedSailOrbit_KeepsItsSailsUnlessItIsOpenedOrRemoved()
    {
        var orbit = Number(Call("swarm_orbit"), "orbit");
        var star = Number(Call("get_value", new { path = "GameMain.localStar.index" }), "value");
        var sails = $"GameMain.data.dysonSpheres[{star}].swarm.orbits[{orbit}].count";
        Call("set_value", new { path = sails, value = 5 });

        var closed = Call("swarm_orbit", new { orbit, open = false });
        save.Game.Refusal("swarm_orbit", new { orbit, removeSails = true });
        var opened = Call("swarm_orbit", new { orbit, removeSails = true, open = true });
        Call("set_value", new { path = sails, value = 0 });
        Call("swarm_orbit", new { orbit, remove = true, open = false });

        Assert.False(Flag(closed, "enabled"));
        Assert.True(Flag(opened, "enabled"));
    }

    [Fact]
    public void ALaunchersOrbit_KeepsItsTiltWhenOnlyItsRadiusChanges()
    {
        var orbit = Number(Call("sail_orbit", new { tilt = 60, turn = 25, ejectors = Array.Empty<int>() }), "orbit");
        var before = Call("swarm_orbit", new { orbit, open = true });
        var radius = before["radius"]!.GetValue<double>() + 5000;

        var wider = Call("swarm_orbit", new { orbit, radius });
        var turned = Call("swarm_orbit", new { orbit, longitude = 0 });
        Call("swarm_orbit", new { orbit, remove = true });

        Assert.Equal(60, before["inclination"]!.GetValue<double>(), 1);
        Assert.Equal(60, wider["inclination"]!.GetValue<double>(), 1);
        Assert.Equal(before["longitude"]!.GetValue<double>(), wider["longitude"]!.GetValue<double>(), 1);
        Assert.Equal(60, turned["inclination"]!.GetValue<double>(), 1);
        Assert.Equal(0, turned["longitude"]!.GetValue<double>(), 1);
    }

    [Fact]
    public void ResearchThatIsTakenOut_TakesWhatNeedsItAlong()
    {
        const string SailLife = "3101";
        const string LongerSailLife = "3102";
        Call("queue_research", new { names = new[] { LongerSailLife } });

        var left = Call("research_queue", new { remove = new[] { SailLife, LongerSailLife } });

        Assert.DoesNotContain("Solar Sail Life", left["queue"]!.ToJsonString(), StringComparison.Ordinal);
        Call("queue_research", new { names = new[] { SailLife } });
    }

    [Fact]
    public void ABeltThatComesBackOnItself_IsRefusedBeforeAnythingIsOrdered()
    {
        var (latitude, longitude) = save.Place();
        var there = At(latitude, longitude + 5);

        var back = Call("belt", new { item = Belt, path = new object[] { At(latitude, longitude), there, At(latitude, longitude + 2) }, instant = true });
        var round = Call("belt", new { item = Belt, path = new object[] { At(latitude, longitude), there, At(latitude + 3, longitude + 5) }, checkOnly = true, instant = true });

        Assert.False(Flag(back, "accepted"), back.ToJsonString());
        Assert.Contains("Collide", back.ToJsonString(), StringComparison.Ordinal);
        Assert.True(Flag(round, "accepted"), round.ToJsonString());
    }

    [Fact]
    public void AMarkersNote_IsCopiedWithIt()
    {
        var (latitude, longitude) = save.Place();
        var beacon = save.Build("Holo Beacon", latitude, longitude);

        Call("marker", new { id = beacon, note = "Mind the gap" });
        var copy = Call("save_blueprint", new { ids = new[] { beacon } });

        Assert.Single(copy["buildings"]!.AsObject());
    }

    [Fact]
    public void AMarkersWord_HasNoMoreLettersThanTheGameDraws()
    {
        var (latitude, longitude) = save.Place();
        var beacon = save.Build("Holo Beacon", latitude, longitude);

        Call("marker", new { id = beacon, word = "HI" });
        save.Game.Refusal("marker", new { id = beacon, name = "Other", word = "HEY" });

        var now = Call("marker", new { id = beacon });
        Assert.Equal("HI", (string?)now["word"]);
        Assert.NotEqual("Other", (string?)now["name"]);
    }

    [Fact]
    public void AnOrderOfResearchThatCannotBe_ChangesNothing()
    {
        const string SailLife = "3101";
        const string LongerSailLife = "3102";
        const string DroneEngine = "2603";
        Call("queue_research", new { names = new[] { LongerSailLife } });
        var before = Call("research_queue").ToJsonString();

        save.Game.Refusal("research_queue", new { remove = new[] { DroneEngine }, first = new[] { LongerSailLife, SailLife } });

        Assert.Equal(before, Call("research_queue").ToJsonString());
        Call("research_queue", new { remove = new[] { LongerSailLife } });
    }

    [Fact]
    public void ACallThatWouldDoNothing_IsRefused()
    {
        var fleet = save.Game.Refusal("fleet", new { order = "launch" });
        save.Game.Refusal("build_by_hand", new { ids = new[] { 0 } });

        Assert.Contains("Name the fleet", fleet, StringComparison.Ordinal);
    }

    [Fact]
    public void ABlueprintOfAnArea_IsBuiltAgainElsewhere()
    {
        var (latitude, longitude) = save.Place();
        save.Build(Depot, latitude, longitude);
        save.Build("Tesla Tower", latitude, longitude + 1.5);
        var copy = Call("save_blueprint", new { latitude = latitude - 1, longitude = longitude - 1, toLatitude = latitude + 1, toLongitude = longitude + 3, foundation = true });
        var (there, east) = save.Place();
        Call("foundation", new { latitude = there, longitude = east, size = 5, restore = true, instant = true });
        var soil = Call("inventory").ToJsonString();

        var pasted = Call("paste_blueprint", new { latitude = there, longitude = east, text = copy["text"]!.GetValue<string>(), foundation = true, instant = true });

        Assert.True(Flag(copy, "foundation"));
        Assert.Equal(2, copy["buildings"]!.AsObject().Count);
        Assert.True(Flag(pasted, "accepted"), pasted.ToJsonString());
        Assert.Equal(2, Number(pasted, "buildings"));
        Assert.True(Number(pasted, "foundationCells") > 0);
        Assert.Equal(soil, Call("inventory").ToJsonString());
        Assert.Equal(0, Number(Call("foundation", new { latitude = there, longitude = east, size = 1, checkOnly = true }), "foundationsNeeded"));
    }

    [Fact]
    public void PlacedBuildings_ArePaidForOnceEach()
    {
        var (latitude, longitude) = save.Place();
        var before = Number(Call("give_items", new { item = Depot, count = 10 }), "carried");

        var placed = Call("place", new { item = Depot, count = 2, latitude, longitude, within = 15 });

        Assert.True(Ids(placed["built"]).Length == 2, placed.ToJsonString());
        Assert.Equal(before - 2, Number(Call("remove_items", new { item = Depot, count = 0 }), "carried"));
    }

    [Fact]
    public void ABlueprintFile_OutsideTheGamesFolder_IsRefused()
    {
        var (latitude, longitude) = save.Place();
        var box = save.Build(Depot, latitude, longitude);

        var refusal = save.Game.Refusal("save_blueprint", new { ids = new[] { box }, file = "../outside.txt" });

        Assert.Contains("inside the game's blueprint folder", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void ASignThatStaysOverABuilding_IsToldOnceAndAgainWhenItGoes()
    {
        const int NotOnAGrid = 1;
        var (latitude, longitude) = save.Place();
        var machine = save.Build("Assembling Machine Mk.I", latitude, longitude);
        var sign = $"GameMain.localPlanet.factory.entitySignPool[{machine}].signType";
        Call("set_value", new { path = sign, value = 0 });
        save.Game.Look();
        save.Game.Look();

        Call("set_value", new { path = sign, value = NotOnAGrid });
        var first = save.Game.Look();
        var shown = save.Game.Look();
        var still = save.Game.Look();
        Call("set_value", new { path = sign, value = 0 });
        save.Game.Look();
        var gone = save.Game.Look();

        Assert.Empty(first);
        Assert.Contains("not on a power grid", Assert.Single(shown), StringComparison.Ordinal);
        Assert.Empty(still);
        Assert.Contains("on a power grid again", Assert.Single(gone), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMecha_SwitchesDropsAndSortsWhatItCarries()
    {
        Call("give_items", new { item = "Iron Ore", count = 40 });
        Call("litter", new { item = "Iron Ore", drop = 40 });
        var cleared = Call("litter", new { removeAll = true });
        var set = Call("mecha", new { shieldSpeed = 1, refillFuel = false });

        Assert.Empty(cleared["lying"]!.AsObject());
        Assert.Equal(1, Number(set["shield"]!, "speed"));
        save.Game.Refusal("mecha", new { shieldSpeed = 4 });
        save.Game.Refusal("respawn");
    }

    [Fact]
    public void NamesAndNotes_AreWrittenOnTheMap()
    {
        var planet = Number(Call("planet"), "id");
        var own = Call("planet")["name"]!.GetValue<string>();

        Assert.Equal("Forge", Call("rename", new { planet, name = "Forge" })["name"]!.GetValue<string>());
        Assert.Equal(own, Call("rename", new { planet, name = "" })["name"]!.GetValue<string>());
        Assert.Contains("Mind the gap", Call("note", new { planet, text = "Mind the gap" }).ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Mind the gap", Call("note", new { planet, text = "" }).ToJsonString(), StringComparison.Ordinal);
    }

    private static object At(double latitude, double longitude)
    {
        return new { latitude, longitude };
    }

    private static bool Flag(JsonNode answer, string name)
    {
        return answer[name]!.GetValue<bool>();
    }

    private static int Number(JsonNode answer, string name)
    {
        return answer[name]!.GetValue<int>();
    }

    private static int[] Ids(JsonNode? ids)
    {
        return ids!.AsArray().Select(id => id!.GetValue<int>()).ToArray();
    }

    private JsonNode Call(string tool, object? arguments = null)
    {
        return save.Game.Call(tool, arguments);
    }
}
