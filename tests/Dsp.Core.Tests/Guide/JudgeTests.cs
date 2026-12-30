using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

public class JudgeTests
{
    private const int Iron = 1001;
    private const int Copper = 1002;
    private const int IronIngot = 1101;
    private const int CopperIngot = 1104;
    private const int Magnet = 1102;
    private const int Coil = 1202;
    private const int Circuit = 1301;
    private const int Blue = 6001;
    private const int Red = 6002;

    [Fact]
    public void AtTheStartItSaysWhatToResearchAndHowToMakeWhatThatTakes()
    {
        var facts = Situation.Begin();
        facts.Planets[0].Built = false;

        var top = Situation.Choose(facts).Top;

        Assert.Equal("Research Electromagnetism", top[0].Title);
        Assert.Equal("Craft 10 Magnetic Coil by hand", top[1].Title);
        Assert.Equal([Iron, Copper], top[1].Needs.Select(n => n.Item).Order());
    }

    [Fact]
    public void WhatTheBagHoldsIsLeftOutOfWhatACraftNeeds()
    {
        var facts = Situation.Begin();
        facts.Player.Bag[CopperIngot] = 100;

        var craft = Situation.Choose(facts).Found["science"].Single(s => s.Key == $"craft:{Coil}");

        Assert.Equal(Iron, Assert.Single(craft.Needs).Item);
    }

    [Fact]
    public void OnceMinersAreOpenTheFirstIngotsComeByMachine()
    {
        var facts = Situation.Begin(1001, 1401);
        Situation.Running(facts, 1601, 0);

        var science = Situation.Choose(facts).Found["science"];

        var dig = science.First(s => s.Key == $"dig:{Iron}");
        Assert.Equal("The first ingots, for machines that do the work", dig.Goal);
        Assert.Equal(Iron, facts.Planets[0].Patches.Single(p => p.At == dig.At).Item);
    }

    [Fact]
    public void AStarvedLineIsFollowedDownToWhatIsMissing()
    {
        var facts = BlueScience();
        Situation.Make(facts, Blue, 60, Trouble.Starved).Missing[Coil] = 4;
        Situation.Make(facts, Coil, 60, Trouble.Starved).Missing[Magnet] = 4;
        Situation.Make(facts, Magnet, 60, Trouble.Starved).Missing[Iron] = 4;
        Planet(facts).Miners.Remove(Iron);

        Assert.Equal($"dig:{Iron}", Situation.Choose(facts).Found["science"][0].Key);
    }

    [Fact]
    public void WhatLiesInBoxesIsBroughtBeforeMoreIsMade()
    {
        var facts = BlueScience();
        Situation.Make(facts, Blue, 60, Trouble.Starved).Missing[Coil] = 4;
        Planet(facts).Stock[Coil] = new StockFacts { Count = 5000, At = Situation.Spot(3, 3) };

        var step = Situation.Choose(facts).Found["science"][0];

        Assert.Equal($"bring:{Coil}:{Situation.Home}", step.Key);
        Assert.Contains("5,000 lie in boxes", step.Detail);
    }

    [Theory]
    [InlineData(2, "It is made on Home. Send it with a logistics station.")]
    [InlineData(400, "400 lie on Third. Send it with a logistics station.")]
    public void AFewLeftoversAreNoStockToSend(long leftOver, string detail)
    {
        var facts = BlueScience(Situation.Play.ShipTech);
        Planet(facts).Labs = new LabFacts();
        facts.Planets.Add(new PlanetFacts { Id = 102, Name = "Next", Star = Situation.Star, Built = true });
        facts.Planets[1].Labs = new LabFacts { Count = 8, Without = { [Blue] = new Place { Planet = 102, X = 200 } } };
        facts.Planets.Add(new PlanetFacts { Id = 103, Name = "Third", Star = Situation.Star, Built = true, Stock = { [Blue] = new StockFacts { Count = leftOver } } });

        Assert.Equal(detail, Situation.Choose(facts).Found["science"].First(s => s.Key == $"bring:{Blue}:102").Detail);
    }

    [Fact]
    public void MachinesFullOfAByProductAskForItToBeTakenAway()
    {
        var facts = BlueScience();
        Situation.Running(facts, 1121, 0.5);
        facts.Research.Current = 2902;
        Situation.Make(facts, Red, 60, Trouble.Starved).Missing[1120] = 4;
        Situation.Make(facts, 1120, 60, Trouble.Full).Blocked[1114] = 4;
        Situation.Labs(facts, 8, Blue);

        Assert.Equal("useup:1114", Situation.Choose(facts).Found["science"][0].Key);
    }

    [Fact]
    public void AMachineWithoutALineIsConnectedFirst()
    {
        var facts = BlueScience();
        Situation.Make(facts, Blue, 60, Trouble.Unplugged);

        Assert.StartsWith("Connect 4 Matrix Labs", Situation.Choose(facts).Found["science"][0].Title);
    }

    [Fact]
    public void MatricesInTheBagGoIntoTheLabs()
    {
        var facts = BlueScience();
        facts.Player.Bag[Blue] = 200;

        Assert.Equal($"put:{Blue}", Situation.Choose(facts).Found["science"][0].Key);
    }

    [Fact]
    public void AGridThatServesTooLittleIsNamedWithWhatItNeeds()
    {
        var facts = BlueScience();
        var grid = Grid(facts, required: 10, steady: 8, served: 0.8);

        var step = Situation.Choose(facts).Found["power"][0];

        Assert.Equal($"power:{Situation.Home}", step.Key);
        Assert.Contains("80%", step.Why);
        Assert.Equal(grid.At, step.At);
    }

    [Fact]
    public void AGridThatIsDownCannotWait()
    {
        var facts = BlueScience();
        Grid(facts, required: 10, steady: 2, served: 0.2);

        Assert.Equal("now", Situation.Choose(facts).Top[0].Kind);
    }

    [Fact]
    public void PlantsWithoutFuelAreFedBeforeMoreAreBuilt()
    {
        var facts = BlueScience();
        Grid(facts, required: 10, steady: 6, served: 0.6).Cold[2204] = 3;
        Planet(facts).Stock[1006] = new StockFacts { Count = 900 };

        var step = Situation.Choose(facts).Found["power"][0];

        Assert.Equal("Bring fuel to 3 Thermal Power Plants", step.Title);
        Assert.Equal(1006, step.Needs[0].Item);
    }

    [Fact]
    public void ANightTheAccumulatorsDoNotLastIsSeenComing()
    {
        var facts = BlueScience();
        var grid = Grid(facts, required: 10, steady: 4, served: 1);
        grid.Solar = [.. Enumerable.Repeat(16.0, 6), .. Enumerable.Repeat(0.0, 12), .. Enumerable.Repeat(16.0, 6)];
        grid.HourSeconds = 60;
        grid.Stored = 1000;
        grid.StoredMost = 1000;

        var step = Situation.Choose(facts).Found["power"][0];

        // Six hours of light, then 6 MW missing: 1,000 MJ last not quite three hours of a minute each.
        Assert.StartsWith("In about 8 minutes", step.Why);
        Assert.Contains("6.0 MW", step.Why);

        grid.Stored = 6000;
        grid.StoredMost = 6000;
        Assert.Empty(Situation.Choose(facts).Found["power"]);
    }

    [Fact]
    public void AnEmptyMechaWithoutFuelComesFirst()
    {
        var facts = BlueScience();
        facts.Player.Energy = 0.05;
        facts.Player.Fuel = 0;
        facts.Player.Bag[1006] = 30;

        var step = Situation.Choose(facts).Top[0];

        Assert.Equal("Put Coal in the mecha's fuel chamber", step.Title);
        Assert.Equal("now", step.Kind);
    }

    [Fact]
    public void AFlightToAnotherStarAsksForWarpers()
    {
        var facts = Situation.Begin(2904);
        facts.Player.CanSail = true;
        facts.Player.CanWarp = true;
        facts.Player.HeadedFor = 2;
        facts.Player.HeadedForName = "Vega";
        facts.Player.HeadedForAway = 4.2;
        facts.Player.Warpers = 1;

        var step = Situation.Choose(facts).Top[0];

        Assert.Equal("Take 3 Space Warpers before you leave", step.Title);
        Assert.Contains("Vega, 4.2 light years", step.Why);

        facts.Player.Warpers = 3;
        Assert.DoesNotContain(Situation.Choose(facts).Top, s => s.Key == "warpers");
    }

    [Fact]
    public void AThreatenedSideAsksForTurretsOnlyWithTheDarkFogOn()
    {
        var facts = BlueScience(1801);
        Planet(facts).Defence.Bases.Add(new BaseFacts { Id = 1, Level = 3, Threat = 0.8, At = Situation.Spot(40, 0), Nearest = Situation.Spot(20, 0) });
        Assert.Empty(Situation.Choose(facts).Found["safety"]);

        facts.DarkFog = true;
        var step = Situation.Choose(facts).Found["safety"][0];

        Assert.Equal("Stand 8 Gauss Turrets facing the Dark Fog base", step.Title);
        Assert.Contains("80% of its next attack", step.Why);
    }

    [Fact]
    public void TurretsInReachCountAndThoseFarOffDoNot()
    {
        var facts = Threatened(level: 0);
        var defence = Planet(facts).Defence;
        defence.Turrets.Add(new TurretFacts { Item = 3001, Count = 4, At = Situation.Spot(-60, 0) });
        Assert.Contains(Situation.Choose(facts).Found["safety"], s => s.Key.StartsWith("turrets:"));

        defence.Turrets.Add(new TurretFacts { Item = 3001, Count = 4, At = Situation.Spot(21, 0) });
        Assert.DoesNotContain(Situation.Choose(facts).Found["safety"], s => s.Key.StartsWith("turrets:"));
    }

    [Fact]
    public void MissileTurretsReachAnySideThroughASignalTower()
    {
        var facts = Threatened(level: 8, 1806);
        facts.Research.Recipes.Add(Situation.Book.Recipe(3007)!.Id);
        var defence = Planet(facts).Defence;
        defence.Turrets.Add(new TurretFacts { Item = 3005, Count = 25, At = Situation.Spot(-60, 0) });
        Assert.Contains(Situation.Choose(facts).Found["safety"], s => s.Key.StartsWith("signal:"));

        defence.SignalTowers = 1;
        Assert.DoesNotContain(Situation.Choose(facts).Found["safety"], s => s.Key.StartsWith("signal:") || s.Key.StartsWith("turrets:"));
    }

    [Fact]
    public void TurretsWithNothingToFireAreLoadedWithWhatThereIs()
    {
        var facts = Threatened(level: 0);
        Planet(facts).Stock[1601] = new StockFacts { Count = 500 };
        Planet(facts).Defence.Turrets.Add(new TurretFacts { Item = 3001, Count = 6, Empty = 5, At = Situation.Spot(20, 0) });

        var step = Situation.Choose(facts).Found["safety"][0];

        Assert.Equal("Load 5 Gauss Turrets", step.Title);
        Assert.Equal(1601, step.Needs[0].Item);
    }

    [Fact]
    public void VeinsThatRunOutSoonCallForTheNextPatch()
    {
        var facts = BlueScience();
        var planet = Planet(facts);
        planet.Made[Iron] = 300;
        var worked = planet.Patches.Single(p => p.Item == Iron);
        worked.Worked = 12;
        worked.Amount = 9000;
        planet.Patches.Add(new PatchFacts { Item = Iron, Amount = 500000, Counted = true, Veins = 20, At = Situation.Spot(30, 30) });

        var step = Assert.Single(Situation.Choose(facts).Found["supply"]);

        Assert.Equal(planet.Patches[^1].At, step.At);
        Assert.Contains("30 minutes", step.Why);

        worked.Counted = false;
        Assert.Empty(Situation.Choose(facts).Found["supply"]);
    }

    [Fact]
    public void AnOreThePlanetLacksIsLookedForOnTheOthers()
    {
        var facts = BlueScience(1413, 2902, 4102);
        facts.Player.CanSail = true;
        facts.Planets.Add(new PlanetFacts { Id = 102, Name = "Next", Star = Situation.Star, Patches = [new PatchFacts { Item = 1004, Veins = 10, Amount = 1e6, Counted = true, At = new Place { Planet = 102, X = 200 } }] });
        Situation.Make(facts, Blue, 200, Trouble.Starved).Missing[1106] = 4;

        var steps = Situation.Choose(facts).Found.Values.SelectMany(l => l);

        var dig = steps.First(s => s.Key == "dig:1004");
        Assert.Equal(102, dig.At!.Planet);
    }

    [Fact]
    public void TheFirstOfEachKindIsShownBeforeASecondOfAny()
    {
        var facts = BlueScience();
        Situation.Labs(facts, 1);
        Situation.Make(facts, Blue, 60, Trouble.Unplugged);
        Grid(facts, required: 10, steady: 8, served: 0.8);

        var advice = Situation.Choose(facts);

        Assert.Equal(["science", "power", "mission"], advice.Top.Select(s => s.Kind));
        Assert.All(advice.Top, s => Assert.False(string.IsNullOrEmpty(s.Goal) || string.IsNullOrEmpty(s.Why)));
    }

    [Fact]
    public void ABuildingWhoseResearchRunsIsNotAskedForYet()
    {
        var facts = BeforeRefining();
        Situation.Make(facts, 1109, 5000);
        Situation.Running(facts, 1102, 0.5);

        Assert.DoesNotContain(Situation.Choose(facts).Found.Values.SelectMany(l => l), s => s.Needs.Any(n => n.Item == Situation.Play.Extractor));
    }

    [Fact]
    public void AMechaThatCannotSailYetIsNotSentToAnotherPlanet()
    {
        var facts = BlueScience(1413, 4102, 2901, 2102, 1402, 1701);
        facts.Planets.Add(new PlanetFacts { Id = 102, Name = "Next", Star = Situation.Star, Patches = [new PatchFacts { Item = 1004, Veins = 10, Amount = 1e6, Counted = true, At = new Place { Planet = 102, X = 200 } }] });
        Situation.Make(facts, Blue, 200, Trouble.Starved).Missing[1106] = 4;
        Situation.Running(facts, Situation.Play.SailTech, 0.5);

        Assert.DoesNotContain(Situation.Choose(facts).Found.Values.SelectMany(l => l), s => s.Key is "dig:1004" or "make:1106");
    }

    [Fact]
    public void AShieldIsAskedForWhereOneCanStand()
    {
        var facts = Threatened(level: 0);
        Planet(facts).Defence.Bases.Clear();
        facts.Research.Recipes.Add(Situation.Book.Recipe(Situation.Play.Safety.Shield)!.Id);
        facts.Hives.Add(new HiveFacts { Star = Situation.Star, StarName = "Sol", Name = "Hive", Level = 5, Attacking = true });
        facts.Planets.Insert(0, new PlanetFacts { Id = 102, Name = "Giant", Star = Situation.Star, Built = true, Gas = true });

        var step = Assert.Single(Situation.Choose(facts).Found["now"], s => s.Key.StartsWith("shield:"));
        Assert.Equal(Situation.Home, step.Planet);

        Planet(facts).Defence.Shields = 1;
        Assert.DoesNotContain(Situation.Choose(facts).Found["now"], s => s.Key.StartsWith("shield:"));
    }

    [Fact]
    public void AFractionatorUsesUpOneHydrogenForEachDeuterium()
    {
        var recipe = Situation.Book.Recipes[115];
        Assert.Equal("Fractionate", recipe.Kind);
        Assert.Equal(100, recipe.In[0].Count);
        Assert.Equal(1, recipe.Uses(recipe.In[0]));

        // For the research that takes every matrix, 6,000 hydrogen a minute is plenty.
        var facts = BlueScience([.. Situation.Book.Techs.Keys]);
        var every = Situation.Book.Techs.Values.First(t => t.InLabs && t.Set.Any(s => s.Item == Blue) && t.Set.Any(s => s.Item == 6005));
        Situation.Running(facts, every.Id, 0.5);
        Situation.Make(facts, Blue, 200, Trouble.Starved).Missing[1121] = 4;
        Planet(facts).Machines[115] = new MachineGroup { Count = 4, Machine = 2314, Capacity = 72, States = { [Trouble.Starved] = 4 }, At = { [Trouble.Starved] = Situation.Spot(5, 5) }, Missing = { [1120] = 4 } };
        Planet(facts).Machines[16] = new MachineGroup { Count = 100, Machine = 2308, Capacity = 6000, States = { [Trouble.None] = 100 } };

        Assert.DoesNotContain(Situation.Choose(facts).Found["science"], s => s.Key == "more:1120");
        Assert.Contains(Situation.Choose(facts).Found["science"], s => s.Key == "bring:1120:101");
    }

    [Fact]
    public void DuringAWarpThereIsNothingLeftToPack()
    {
        var facts = Situation.Begin(2904);
        facts.Player.CanSail = true;
        facts.Player.CanWarp = true;
        facts.Player.HeadedFor = 2;
        facts.Player.HeadedForName = "Vega";
        facts.Player.Warpers = 0;
        facts.Player.Star = 0;
        Assert.DoesNotContain(Situation.Choose(facts).Top, s => s.Key == "warpers");

        // At a star without a factory, the way home takes one.
        facts.Player.Star = 3;
        var step = Situation.Choose(facts).Top[0];
        Assert.Equal("Take 1 Space Warper before you leave", step.Title);
        facts.Player.Warpers = 1;
        Assert.DoesNotContain(Situation.Choose(facts).Top, s => s.Key == "warpers");
    }

    [Fact]
    public void AtNightAccumulatorsThatLastAreLeftAlone()
    {
        var facts = BlueScience();
        var grid = Grid(facts, required: 10, steady: 4, served: 1);
        grid.Solar = [.. Enumerable.Repeat(0.0, 6), .. Enumerable.Repeat(24.0, 12), .. Enumerable.Repeat(0.0, 6)];
        grid.HourSeconds = 60;
        grid.Stored = 5000;
        grid.StoredMost = 6000;
        Assert.Empty(Situation.Choose(facts).Found["power"]);

        // 6 MW missing: 720 MJ last two hours of a minute each.
        grid.Stored = 720;
        var step = Situation.Choose(facts).Found["power"][0];
        Assert.Contains("lives on its accumulators", step.Why);
        Assert.Contains("They last about 2 minutes more", step.Why);
    }

    [Fact]
    public void CollectorsThatBringTooLittleGetMoreOfTheirKind()
    {
        var facts = HydrogenFrom(collectors: 10);
        var step = Situation.Choose(facts).Found["mission"].Single(s => s.Key == "collect:1120:102");
        Assert.StartsWith("Add 12 Orbital Collectors for Hydrogen", step.Title);

        // A gas giant holds forty of them: then refineries make the rest.
        var full = Situation.Choose(HydrogenFrom(collectors: 40)).Found["mission"].Select(s => s.Key).ToList();
        Assert.Contains("make:1120", full);
        Assert.DoesNotContain("look:1120", full);
    }

    [Fact]
    public void TheResearchAfterTheOneThatRunsIsQueuedAlsoWhenItWaitsForIt()
    {
        var facts = BeforeRefining();
        Situation.Running(facts, 1102, 0.5);

        var step = Situation.Choose(facts).Found["mission"][0];

        Assert.Equal("Queue Energy Matrix", step.Title);
    }

    [Fact]
    public void ALaterScienceWaitsWhileAnEarlierOneWaitsForResearch()
    {
        var facts = Situation.Begin(1001, 1401, 1601, 1201);
        Situation.Running(facts, 1002, 0.5);
        foreach (var item in new[] { Iron, Copper, IronIngot, CopperIngot, Magnet, Coil, Circuit })
        {
            Situation.Make(facts, item, 5000);
        }

        Assert.DoesNotContain(Situation.Choose(facts).Found["mission"], s => s.Goal == "Red science, the way to other planets");
    }

    [Theory]
    [InlineData(5000, "Build 25 Thermal Power Plants")]
    [InlineData(900, "Build 15 Thermal Power Plants")]
    [InlineData(100, "Build 30 Wind Turbines")]
    public void NoMorePlantsAreAskedForThanThePlanetCanFeed(double coal, string title)
    {
        var facts = BlueScience(1413);
        Planet(facts).Miners.Clear();
        Planet(facts).Machines.Clear();
        Situation.Make(facts, 1006, coal);
        Grid(facts, required: 40, steady: 0, served: 0.6).Steady = 0;

        Assert.Equal(title, Situation.Choose(facts).Found["power"][0].Title);
    }

    [Fact]
    public void AGridNothingCanFeedYetAsksForFuel()
    {
        var facts = BlueScience(1413);
        Planet(facts).Wind = 0;
        Planet(facts).Sun = 0;
        Planet(facts).Patches.Add(new PatchFacts { Item = 1006, Amount = 1e6, Counted = true, Veins = 12, At = Situation.Spot(8, 8) });
        Grid(facts, required: 40, steady: 0, served: 0.6);

        var step = Situation.Choose(facts).Found["power"][0];

        Assert.NotEmpty(step.Title);
        Assert.Contains("60% of the power", step.Why);
    }

    [Fact]
    public void AVeinThePlayerHasNotSeenIsNotPointedAt()
    {
        var facts = Situation.Begin(1001, 1401);
        Situation.Running(facts, 1601, 0);
        foreach (var patch in Planet(facts).Patches)
        {
            patch.At = null;
            patch.Counted = false;
        }

        var dig = Situation.Choose(facts).Found["science"].First(s => s.Key == $"dig:{Iron}");

        Assert.Null(dig.At);
        Assert.Equal("There is some on Home. Look round for it.", dig.Detail);
        Assert.Null(Panel.Where(dig, facts));
    }

    [Fact]
    public void ALineThatLivesOnLogsIsMadeAnotherWay()
    {
        var facts = BlueScience(1121, 1122, 1123);
        var organic = Situation.Book.Recipe(1117)!;
        facts.Research.Recipes.Add(organic.Id);
        Situation.Make(facts, Blue, 200, Trouble.Starved).Missing[1117] = 4;
        Planet(facts).Machines[54] = new MachineGroup { Count = 2, Machine = 2303, Capacity = 10, States = { [Trouble.Starved] = 2 }, At = { [Trouble.Starved] = Situation.Spot(5, 5) }, Missing = { [1030] = 2 } };
        foreach (var part in organic.In)
        {
            Situation.Make(facts, part.Item, 5000);
        }

        Assert.Equal("make:1117", Situation.Choose(facts).Found["science"][0].Key);
    }

    [Fact]
    public void ChargingTheMechaIsNoReasonToCallAGridFull()
    {
        var facts = BlueScience();
        var grid = Grid(facts, required: 5, steady: 10, served: 1);
        grid.Charging = 4.8;
        Assert.Empty(Situation.Choose(facts).Found["power"]);
    }

    [Fact]
    public void OnlyWhatIsStillMissingIsCraftedByHand()
    {
        var facts = Situation.Begin();
        facts.Player.Bag[Coil] = 8;

        var craft = Situation.Choose(facts).Found["science"].Single(s => s.Key == $"craft:{Coil}");

        Assert.Equal("Craft 2 Magnetic Coil by hand", craft.Title);
        Assert.Equal(2, craft.Needs.Single(n => n.Item == Iron).Count);
    }

    [Fact]
    public void WithTheMissionDoneAndNothingWrongItIsQuiet()
    {
        var facts = Situation.Begin([.. Situation.Book.Techs.Keys]);
        facts.MissionDone = true;

        Assert.Empty(Situation.Choose(facts).Top);
    }

    /// <summary>A small factory that makes blue science, with a research running and labs that wait for matrices.</summary>
    private static Facts BlueScience(params int[] techs)
    {
        var facts = Situation.Begin([1002, 1201, 1401, 1601, 1412, 1111, .. techs]);
        foreach (var (item, rate) in new[] { (Iron, 2000.0), (Copper, 2000), (1005, 2000), (IronIngot, 2000), (CopperIngot, 2000), (Magnet, 2000), (Coil, 2000), (Circuit, 2000), (Blue, 200) })
        {
            Situation.Make(facts, item, rate);
        }
        Situation.Running(facts, 1411, 0.5);
        Situation.Labs(facts, 4);
        return facts;
    }

    /// <summary>A factory with blue science and all that comes before oil.</summary>
    private static Facts BeforeRefining()
    {
        var facts = BlueScience(1701, 1402, 1602, 4101, 1411);
        foreach (var tech in new[] { 1102, 1111 })
        {
            facts.Research.Done.Remove(tech);
            facts.Research.Recipes.ExceptWith(Situation.Book.Tech(tech).Opens);
        }
        return facts;
    }

    /// <summary>A factory on its way to red science, whose hydrogen comes from collectors round one gas giant.</summary>
    private static Facts HydrogenFrom(int collectors)
    {
        var facts = BlueScience(1102, 1111, 1120);
        foreach (var building in new[] { Situation.Play.Collector, 2308, Situation.Play.Extractor })
        {
            facts.Research.Recipes.Add(Situation.Book.Recipe(building)!.Id);
        }
        facts.Research.Recipes.Add(16);
        Situation.Make(facts, 1007, 5000);
        Situation.Make(facts, 1109, 5000);
        Situation.Make(facts, Red, 100, Trouble.Starved).Missing[1120] = 4;
        var group = new MachineGroup { Count = collectors, Machine = Situation.Play.Collector, Capacity = 10, States = { [Trouble.None] = collectors } };
        facts.Planets.Add(new PlanetFacts { Id = 102, Name = "Giant", Star = Situation.Star, Built = true, Gas = true, Miners = { [1120] = group } });
        return facts;
    }

    private static Facts Threatened(int level, params int[] techs)
    {
        var facts = BlueScience([1801, .. techs]);
        facts.DarkFog = true;
        Planet(facts).Defence.Bases.Add(new BaseFacts { Id = 1, Level = level, Threat = 0.9, At = Situation.Spot(40, 0), Nearest = Situation.Spot(20, 0) });
        return facts;
    }

    private static GridFacts Grid(Facts facts, double required, double steady, double served)
    {
        var grid = new GridFacts { Required = required, Steady = steady, Served = served, At = Situation.Spot(2, 2), Generators = { [2203] = 5 } };
        Planet(facts).Grids.Add(grid);
        return grid;
    }

    private static PlanetFacts Planet(Facts facts)
    {
        return Situation.Planet(facts);
    }
}
