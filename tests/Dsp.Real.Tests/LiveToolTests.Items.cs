using System.Text.Json.Nodes;

namespace Dsp.Real.Tests;

/// <summary>What the player carries, in the hand and out of it, before and after a tool.</summary>
public partial class LiveToolTests
{
    private const int IronPlate = 1101;

    [Fact]
    public void WhatDoesNotFitIntoTheInventory_StaysWhereItWas()
    {
        const int Drones = 5;
        var (latitude, longitude) = save.Place();
        var station = save.Build("Interstellar Logistics Station", latitude, longitude);
        var box = save.Build(Depot, latitude + 4, longitude);
        Call("give_items", new { item = "Logistics Drone", count = Drones });
        Call("station", new { id = station, drones = Drones });
        Call("give_items", new { item = "Coal", count = 10 });
        Call("put_in_building", new { id = box, item = "Coal", count = 10 });
        Call("remove_items", new { item = "Coal", count = int.MaxValue });
        Call("remove_items", new { item = "Logistics Drone", count = int.MaxValue });

        Call("give_items", new { item = "Iron Ore", count = 1000000 });
        var kept = Call("station", new { id = station, drones = 0 });
        var taken = Call("take_from_building", new { id = box, item = "Coal", count = 10 });
        var held = Value("GameMain.mainPlayer.inhandItemCount");
        Call("remove_items", new { item = "Iron Ore", count = int.MaxValue });
        var free = Call("station", new { id = station, drones = 0 });

        Assert.Equal(Drones, Number(kept["drones"]!, "idle"));
        Assert.Equal(0, Number(taken, "taken"));
        Assert.Equal(10, Number(taken, "leftInside"));
        Assert.Equal(0, held);
        Assert.Equal(0, Number(free["drones"]!, "idle"));
        Assert.Equal(Drones, Number(Call("remove_items", new { item = "Logistics Drone", count = int.MaxValue }), "removed"));
    }

    [Fact]
    public void Foundation_IsPaidWithFoundationsAndNotWithWhatIsInTheHand()
    {
        const int Plates = 50;
        var (latitude, longitude) = save.Place();
        Call("foundation", new { latitude, longitude, size = 5, restore = true, instant = true });
        Call("give_items", new { item = "Foundation", count = 200 });
        var reach = Value("GameMain.mainPlayer.mecha.buildArea");
        Call("set_value", new { path = "GameMain.mainPlayer.mecha.buildArea", value = 100000 });
        Hold(IronPlate, Plates);

        var laid = Call("foundation", new { latitude, longitude, size = 3 });
        var held = Value("GameMain.mainPlayer.inhandItemCount");
        Hold(0, 0);
        Call("set_value", new { path = "GameMain.mainPlayer.mecha.buildArea", value = reach });

        Assert.True(Flag(laid, "done"), laid.ToJsonString());
        Assert.Equal(9, Number(laid, "foundationsUsed"));
        Assert.Equal(Plates, held);
    }

    [Fact]
    public void BuildingAtOnce_CostsNothingInTheHandNorInTheInventoryNorInTheRecordOfSoil()
    {
        const int Held = 7;
        var (latitude, longitude) = save.Place();
        var box = save.Build(Depot, latitude, longitude);
        var boxId = Number(Call("get_value", new { path = $"GameMain.localPlanet.factory.entityPool[{box}].protoId" }), "value");
        var text = Call("save_blueprint", new { latitude = latitude - 1, longitude = longitude - 1, toLatitude = latitude + 1, toLongitude = longitude + 1, foundation = true })["text"]!.GetValue<string>();
        var (there, east) = save.Place();
        Call("foundation", new { latitude = there, longitude = east, size = 5, restore = true, instant = true });
        Call("give_items", new { item = Depot, count = 3 });
        var before = Call("inventory").ToJsonString();
        var soilGot = SoilGot();
        Hold(boxId, Held);

        var pasted = Call("paste_blueprint", new { latitude = there, longitude = east, text, foundation = true, instant = true });
        var held = Value("GameMain.mainPlayer.inhandItemCount");
        Hold(0, 0);

        Assert.True(Flag(pasted, "accepted"), pasted.ToJsonString());
        Assert.Equal(Held, held);
        Assert.Equal(before, Call("inventory").ToJsonString());
        Assert.Equal(soilGot, SoilGot());
    }

    [Fact]
    public void Fuel_IsSwappedOnlyWhereTheNewOneArrives()
    {
        var (latitude, longitude) = save.Place();
        var first = save.Build("Thermal Power Plant", latitude, longitude);
        var second = save.Build("Thermal Power Plant", latitude + 6, longitude);
        Call("remove_items", new { item = "Coal", count = int.MaxValue });
        Call("remove_items", new { item = "Energetic Graphite", count = int.MaxValue });
        Call("give_items", new { item = "Coal", count = 10 });
        Call("load", new { ids = new[] { first, second }, item = "Coal", count = 5 });
        Call("give_items", new { item = "Energetic Graphite", count = 5 });

        var loaded = Call("load", new { ids = new[] { first, second }, item = "Energetic Graphite", count = 5 });
        var left = Call("load", new { ids = new[] { second }, item = "Coal", count = 5 });

        Assert.Equal([5, 0], loaded.AsArray().Select(one => Number(one!, "holds")));
        Assert.Equal(5, Number(left[0]!, "holds"));
        Assert.Equal(5, Number(left[0]!, "carried"));
    }

    [Fact]
    public void Metadata_IsNeverSpentUnlessTheCallSaysSo()
    {
        const int BlueMatrix = 6001;
        const long OtherSave = 1;
        Call("call_function", new { path = "DSPGame.propertySystem.SetItemProduction", arguments = new object[] { OtherSave, BlueMatrix, 1000 } });
        try
        {
            var refusal = save.Game.Refusal("metadata_to_items", new { item = "Electromagnetic Matrix", count = 6 });

            Assert.Contains("spendMetadata", refusal, StringComparison.Ordinal);
            Assert.Equal(1000, Number(Call("metadata")["has"]!, "Electromagnetic Matrix"));
        }
        finally
        {
            Call("call_function", new { path = "DSPGame.propertySystem.SetItemProduction", arguments = new object[] { OtherSave, BlueMatrix, 0 } });
        }
    }

    [Fact]
    public void Metadata_IsNotSpentOnResearchThatIsDone()
    {
        Call("unlock_research", new { names = new[] { "Electromagnetism" } });

        var refusal = save.Game.Refusal("buy_research", new { name = "Electromagnetism", spendMetadata = true });

        Assert.Contains("done already", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void Metadata_TellsWhatOfItsItemsFoundNoRoom()
    {
        const int BlueMatrix = 6001;
        const long OtherSave = 1;
        Call("remove_items", new { item = "Electromagnetic Matrix", count = int.MaxValue });
        Call("give_items", new { item = "Stone", count = 100000 });
        Call("call_function", new { path = "DSPGame.propertySystem.SetItemProduction", arguments = new object[] { OtherSave, BlueMatrix, 1000 } });
        try
        {
            var taken = Call("metadata_to_items", new { item = "Electromagnetic Matrix", count = 6, spendMetadata = true });

            Assert.Equal(6, Number(taken["noRoomSoDropped"]!, "Electromagnetic Matrix"));
        }
        finally
        {
            Call("call_function", new { path = "DSPGame.propertySystem.SetItemProduction", arguments = new object[] { OtherSave, BlueMatrix, 0 } });
            Call("remove_items", new { item = "Stone", count = int.MaxValue });
        }
    }

    private int SoilGot()
    {
        const int SoilGotFeature = 2130001;
        return Call("call_function", new { path = "GameMain.history.GetFeatureValue", arguments = new[] { SoilGotFeature } })["returned"]!.GetValue<int>();
    }

    private double Value(string path)
    {
        return Call("get_value", new { path })["value"]!.GetValue<double>();
    }

    private void Hold(int item, int count)
    {
        Call("call_function", new { path = "GameMain.mainPlayer.SetHandItemId_Unsafe", arguments = new[] { item } });
        Call("call_function", new { path = "GameMain.mainPlayer.SetHandItemCount_Unsafe", arguments = new[] { count } });
    }
}
