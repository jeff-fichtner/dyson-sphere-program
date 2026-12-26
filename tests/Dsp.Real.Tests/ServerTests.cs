using System.Diagnostics;
using System.Text.Json;
using Dsp.Core.Saves;
using Dsp.Extract;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Dsp.Real.Tests;

/// <summary>The built server, started over stdio the way Claude Code starts it.</summary>
public sealed class ServerFixture : IAsyncLifetime
{
    public McpClient Client { get; private set; } = null!;

    /// <summary>The server's build output, in the same configuration as these tests.</summary>
    public static string ServerDll
    {
        get
        {
            var testBin = new DirectoryInfo(AppContext.BaseDirectory);
            var framework = testBin.Name;
            var configuration = testBin.Parent!.Name;
            var root = testBin.Parent!.Parent!.Parent!.Parent!.Parent!.FullName;
            var dll = Path.Combine(root, "src", "Dsp.Mcp", "bin", configuration, framework, "dsp-mcp.dll");
            return File.Exists(dll) ? dll : throw new FileNotFoundException("Build the solution first; the server is not at " + dll);
        }
    }

    public static Dictionary<string, string?> Environment()
    {
        var s = Machine.Settings;
        return new()
        {
            ["DSP_INSTALL"] = s.Install,
            ["DSP_BLUEPRINT_DIR"] = s.GameBlueprints,
            ["DSP_REPO_BLUEPRINTS"] = s.RepoBlueprints,
            ["DSP_GAME_DATA"] = s.GameData,
            ["DSP_SAVE_DIR"] = s.Saves,
            ["DSP_EDITED_SAVE_DIR"] = s.EditedSaves,
        };
    }

    public async ValueTask InitializeAsync()
    {
        Client = await Start(Environment());
    }

    public static Task<McpClient> Start(Dictionary<string, string?> environment)
    {
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "dsp",
            Command = "dotnet",
            Arguments = [ServerDll],
            EnvironmentVariables = environment,
        });
        return McpClient.CreateAsync(transport);
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
    }
}

public sealed class ServerTests(ServerFixture server) : IClassFixture<ServerFixture>
{
    private async Task<(bool IsError, JsonElement Json, string Text)> Call(string tool, Dictionary<string, object?> arguments)
    {
        var result = await server.Client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        var json = result.IsError == true ? default : JsonDocument.Parse(text).RootElement.Clone();
        return (result.IsError == true, json, text);
    }

    [Fact]
    public async Task TheServer_OffersItsTools()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Superset(new HashSet<string> { "list_blueprints", "inspect_blueprint", "lookup", "plan_goal" }, tools.Select(t => t.Name).ToHashSet());
    }

    [Fact]
    public async Task EditSave_WritesACopyInTheEditedFolder_AndInspectSaveReadsItBack()
    {
        var save = Path.GetFileNameWithoutExtension(Machine.SaveWithMachines);
        var name = $"server-test-{Guid.NewGuid():N}";
        var written = Path.Combine(Machine.Settings.EditedSaves, name + ".dsv");
        var before = (new FileInfo(Machine.SaveWithMachines).Length, File.GetLastWriteTimeUtc(Machine.SaveWithMachines));
        try
        {
            var edit = new Dictionary<string, object?> { ["kind"] = "Items", ["holder"] = "inventory", ["item"] = "Soil Pile", ["amount"] = 4321 };
            var (isError, json, text) = await Call("edit_save", new() { ["save"] = save, ["name"] = name, ["edits"] = new[] { edit } });

            Assert.False(isError, text);
            var change = json.GetProperty("result").GetProperty("changes")[0];
            Assert.Equal(4321, change.GetProperty("new").GetInt64());
            Assert.True(File.Exists(written));

            var (_, shown, _) = await Call("inspect_save", new() { ["save"] = name, ["edited"] = true });
            Assert.Equal(4321, shown.GetProperty("state").GetProperty("soil").GetInt64());

            var (refused, _, message) = await Call("edit_save", new() { ["save"] = save, ["name"] = name, ["edits"] = new[] { edit } });
            Assert.True(refused);
            Assert.Contains("already exists", message, StringComparison.Ordinal);
            Assert.Equal(before, (new FileInfo(Machine.SaveWithMachines).Length, File.GetLastWriteTimeUtc(Machine.SaveWithMachines)));
        }
        finally
        {
            File.Delete(written);
        }
    }

    [Fact]
    public async Task ListBlueprints_FindsCircuitBlueprintsAndWhatTheyMake()
    {
        var (isError, json, text) = await Call("list_blueprints", new() { ["search"] = "Circuits 360" });

        Assert.False(isError, text);
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", json.GetProperty("gameBuild").GetString());
        var circuits = json.GetProperty("blueprints").EnumerateArray().Single(b => b.GetProperty("path").GetString() == "Circuits 360.txt");
        Assert.Equal("Circuit Board", circuits.GetProperty("makes").GetString());
        Assert.All(json.GetProperty("blueprints").EnumerateArray(), b => Assert.Contains("Circuits 360", b.GetProperty("path").GetString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task InspectBlueprint_ReportsRatesFromTheGamesCopy()
    {
        var (isError, json, text) = await Call("inspect_blueprint", new() { ["path"] = "Circuits 360.txt" });

        Assert.False(isError, text);
        Assert.Equal("game", json.GetProperty("readFrom").GetString());
        var output = json.GetProperty("report").GetProperty("outputs")[0];
        Assert.Equal("Circuit Board", output.GetProperty("item").GetString());
        Assert.Equal(540, output.GetProperty("perMinute").GetDouble());
    }

    [Fact]
    public async Task InspectBlueprint_NamesAMissingPath()
    {
        var (isError, _, text) = await Call("inspect_blueprint", new() { ["path"] = "No Such Blueprint.txt" });

        Assert.True(isError);
        Assert.Contains("No blueprint at \"No Such Blueprint.txt\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lookup_FindsARecipeAndWhatUnlocksIt()
    {
        var (isError, json, text) = await Call("lookup", new() { ["query"] = "Graphene", ["kind"] = "recipe" });

        Assert.False(isError, text);
        var recipe = json.GetProperty("recipes")[0];
        Assert.Equal("Graphene", recipe.GetProperty("name").GetString());
        Assert.Equal("chemical plant", recipe.GetProperty("machine").GetString());
        Assert.False(string.IsNullOrEmpty(recipe.GetProperty("unlockedBy").GetString()));
        Assert.False(json.TryGetProperty("items", out _));
    }

    [Fact]
    public async Task PlanGoal_PlansPlasticFromCrudeOil()
    {
        var (isError, json, text) = await Call("plan_goal", new()
        {
            ["targets"] = new[] { new { item = "Plastic", perMinute = 60 } },
        });

        Assert.False(isError, text);
        var steps = json.GetProperty("plan").GetProperty("steps").EnumerateArray().ToList();
        var refining = steps.Single(s => s.GetProperty("item").GetString() == "Refined Oil");
        Assert.Equal(4, refining.GetProperty("machines").GetDouble());
    }

    [Fact]
    public async Task PlanGoal_TakesOptionsByName()
    {
        var (isError, json, text) = await Call("plan_goal", new()
        {
            ["targets"] = new[] { new { item = "Graphene", perMinute = 60 } },
            ["recipes"] = new Dictionary<string, string> { ["Graphene"] = "Graphene (advanced)" },
            ["machines"] = new Dictionary<string, string> { ["Chemical"] = "Quantum Chemical Plant" },
        });

        Assert.False(isError, text);
        var step = json.GetProperty("plan").GetProperty("steps")[0];
        Assert.Equal("Graphene (advanced)", step.GetProperty("recipe").GetString());
        Assert.Equal("Quantum Chemical Plant", step.GetProperty("machine").GetString());
    }

    [Fact]
    public async Task PlanGoal_SpraysAProliferator()
    {
        var (isError, json, text) = await Call("plan_goal", new()
        {
            ["targets"] = new[] { new { item = "Electromagnetic Matrix", perMinute = 60 } },
            ["proliferator"] = "Proliferator Mk.III",
            ["spray"] = "speed",
            ["raw"] = new[] { "Proliferator Mk.III" },
        });

        Assert.False(isError, text);
        var plan = json.GetProperty("plan");
        var labs = plan.GetProperty("steps").EnumerateArray().Single(s => s.GetProperty("item").GetString() == "Electromagnetic Matrix");
        Assert.Equal("speed +100%", labs.GetProperty("proliferated").GetString());
        Assert.True(plan.GetProperty("proliferator").GetProperty("perMinute").GetDouble() > 0);
    }

    [Fact]
    public async Task BuildPlan_MakesABlueprintPreviewForStepsWithATemplate()
    {
        var (isError, json, text) = await Call("build_plan", new()
        {
            ["targets"] = new[] { new { item = "Electromagnetic Matrix", perMinute = 120 } },
        });

        Assert.False(isError, text);
        var circuits = json.GetProperty("steps").EnumerateArray().Single(s => s.GetProperty("item").GetString() == "Circuit Board");
        Assert.StartsWith("p", circuits.GetProperty("previewId").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(circuits.GetProperty("from").GetString()));
        Assert.DoesNotContain("AI/", circuits.GetProperty("from").GetString(), StringComparison.Ordinal);
        Assert.True(circuits.GetProperty("machines").GetInt32() >= circuits.GetProperty("machinesNeeded").GetInt32());
    }

    [Fact]
    public async Task ListSaves_ShowsTheNewestSaveFirst()
    {
        var (isError, json, text) = await Call("list_saves", new());

        Assert.False(isError, text);
        var newest = Path.GetFileNameWithoutExtension(Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").MaxBy(File.GetLastWriteTimeUtc));
        var first = json.GetProperty("saves")[0];
        Assert.Equal(newest, first.GetProperty("name").GetString());
        Assert.True(first.GetProperty("stars").GetInt32() > 0);
    }

    [Fact]
    public async Task SaveScreenshot_ReturnsThePicture()
    {
        var newest = Path.GetFileNameWithoutExtension(Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").MaxBy(File.GetLastWriteTimeUtc))!;

        var result = await server.Client.CallToolAsync("save_screenshot", new Dictionary<string, object?> { ["name"] = newest }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotEqual(true, result.IsError);
        var image = Assert.Single(result.Content.OfType<ImageContentBlock>());
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], image.DecodedData.ToArray().Take(4));
    }

    [Fact]
    public async Task SaveProgress_ShowsTheNewestSavesResearch()
    {
        var (isError, json, text) = await Call("save_progress", new() { ["save"] = "newest" });

        Assert.False(isError, text);
        var newest = Path.GetFileNameWithoutExtension(Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").MaxBy(File.GetLastWriteTimeUtc));
        Assert.Equal(newest, json.GetProperty("save").GetProperty("name").GetString());
        Assert.Contains(json.GetProperty("unlocked").EnumerateArray(), r => r.GetString() == "Iron Ingot");
    }

    [Fact]
    public async Task PlanGoal_WithASave_UsesItsBestUnlockedMachine_AndNamesTheSave()
    {
        var save = SaveWithMachines();
        var (_, progress, _) = await Call("save_progress", new() { ["save"] = save });
        var smelter = progress.GetProperty("bestMachines").GetProperty("smelter").GetString();
        Assert.False(string.IsNullOrEmpty(smelter));

        var (isError, json, text) = await Call("plan_goal", new()
        {
            ["targets"] = new[] { new { item = "Iron Ingot", perMinute = 60 } },
            ["save"] = save,
        });

        Assert.False(isError, text);
        Assert.Equal(save, json.GetProperty("save").GetProperty("name").GetString());
        Assert.Equal(smelter, json.GetProperty("plan").GetProperty("steps")[0].GetProperty("machine").GetString());
    }

    [Fact]
    public async Task ResearchPath_LeavesOutWhatTheSaveHasDone()
    {
        var (isError, json, text) = await Call("research_path", new() { ["item"] = "Universe Matrix", ["save"] = "newest" });

        Assert.False(isError, text);
        var data = Machine.Fresh;
        var newest = Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").MaxBy(File.GetLastWriteTimeUtc)!;
        var progress = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data).Read(newest);
        var steps = json.GetProperty("steps").EnumerateArray().ToList();
        Assert.All(steps, s => Assert.False(progress.Research.TryGetValue(s.GetProperty("id").GetInt32(), out var state) && state.Unlocked));
        var done = progress.Research.Any(r => r.Value.Unlocked && data.TechsById.TryGetValue(r.Key, out var t) && t.Name == "Universe Matrix");
        if (!done)
        {
            Assert.Contains(steps, s => s.GetProperty("name").GetString() == "Universe Matrix");
        }
    }

    [Fact]
    public async Task ResearchPath_NamesAnUnknownResearch()
    {
        var (isError, _, text) = await Call("research_path", new() { ["research"] = "Warp Drive Deluxe" });

        Assert.True(isError);
        Assert.Contains("No research is named \"Warp Drive Deluxe\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resources_ShowsWhatTheNewestSavesPlanetsHold()
    {
        var (isError, json, text) = await Call("resources", new() { ["save"] = "newest", ["item"] = "Iron Ore" });

        Assert.False(isError, text);
        var iron = Assert.Single(json.GetProperty("totals").EnumerateArray());
        Assert.Equal("Iron Ore", iron.GetProperty("kind").GetString());
        Assert.True(iron.GetProperty("veins").GetInt32() > 0);
        Assert.All(json.GetProperty("planets").EnumerateArray(), p => Assert.All(p.GetProperty("veins").EnumerateArray(), v => Assert.Equal("Iron Ore", v.GetProperty("kind").GetString())));
    }

    [Fact]
    public async Task Resources_OnAPlanetWithAFactory_ShowsWhatItsVeinsHoldNow()
    {
        var inspector = new SaveInspector(SaveProgressReader.For(Machine.Settings.Install, Machine.Fresh), Machine.Fresh);
        var now = inspector.Save(Machine.SaveWithMachines).Planets
            .Select(p => (p.Planet, Groups: inspector.Veins(Machine.SaveWithMachines, p.Planet)))
            .Where(p => p.Groups.Count > 0)
            .ToList();
        Assert.NotEmpty(now);

        var (isError, json, text) = await Call("resources", new() { ["save"] = SaveWithMachines() });

        Assert.False(isError, text);
        var shown = json.GetProperty("planets").EnumerateArray().ToDictionary(p => p.GetProperty("planet").GetInt32());
        Assert.All(now, p => Assert.Equal(
            p.Groups
                .Where(g => g.OilPerSecond is null)
                .GroupBy(g => g.Item)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (g.Key, g.Count(), g.Sum(x => x.Veins), g.Sum(x => x.Amount))),
            shown[p.Planet].GetProperty("veins").EnumerateArray()
                .Where(v => v.TryGetProperty("amount", out _))
                .Select(v => (v.GetProperty("kind").GetString()!, v.GetProperty("groups").GetInt32(), v.GetProperty("veins").GetInt32(), v.GetProperty("amount").GetInt64()))));
    }

    [Fact]
    public async Task TwoServers_ExtractingTheSameGameAtOnce_BothAnswer()
    {
        var folder = Directory.CreateTempSubdirectory("dsp-data-");
        try
        {
            var environment = ServerFixture.Environment();
            environment["DSP_GAME_DATA"] = folder.FullName;
            await using var first = await ServerFixture.Start(environment);
            await using var second = await ServerFixture.Start(environment);
            var arguments = new Dictionary<string, object?> { ["query"] = "Iron Ingot" };

            var answers = await Task.WhenAll(new[] { first, second }
                .Select(s => s.CallToolAsync("lookup", arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask()));

            Assert.All(answers, a => Assert.False(a.IsError == true, string.Concat(a.Content.OfType<TextContentBlock>().Select(t => t.Text))));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ProductionRates_AddUpASavesFactories()
    {
        var (isError, json, text) = await Call("production_rates", new() { ["save"] = SaveWithMachines(), ["window"] = "10 minutes" });

        Assert.False(isError, text);
        Assert.Equal("10 minutes", json.GetProperty("window").GetString());
        Assert.True(json.GetProperty("factories").GetInt32() > 0);
        Assert.True(json.GetProperty("powerMW").GetProperty("generated").GetDouble() > 0);
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items, i => i.GetProperty("item").GetString() == "Iron Ingot");
        Assert.All(items, i => Assert.Equal(Math.Round(i.GetProperty("made").GetDouble() - i.GetProperty("used").GetDouble(), 1), i.GetProperty("net").GetDouble(), 1));
    }

    [Fact]
    public async Task CompareSaves_ShowsWhatChangedBetweenTwoSavesOfOneGame()
    {
        var two = Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv")
            .Select(SaveHeaderReader.Read)
            .Where(s => s.Complete && s.Galaxy is not null)
            .GroupBy(s => (s.Galaxy!.Seed, s.Galaxy.CreatedAt))
            .Where(g => g.Count() > 1)
            .MaxBy(g => g.Max(s => s.SavedAt))!
            .OrderByDescending(s => s.PlayTime)
            .Take(2)
            .Select(s => s.Name)
            .ToList();

        var (isError, json, text) = await Call("compare_saves", new() { ["from"] = two[1], ["to"] = two[0] });

        Assert.False(isError, text);
        Assert.Equal(two[1], json.GetProperty("from").GetProperty("name").GetString());
        Assert.Equal(two[0], json.GetProperty("to").GetProperty("name").GetString());
        Assert.True(json.GetProperty("playTimeHours").GetProperty("after").GetDouble() >= json.GetProperty("playTimeHours").GetProperty("before").GetDouble());
    }

    [Fact]
    public async Task CompareSaves_BuildingChanges_AddUpToEachPlanetsCounts()
    {
        var complete = Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv")
            .Where(p => SaveHeaderReader.Read(p).Complete)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(Path.GetFileNameWithoutExtension)
            .ToList();

        var (isError, json, text) = await Call("compare_saves", new() { ["from"] = complete[^1], ["to"] = complete[0] });

        Assert.False(isError, text);
        var buildings = json.GetProperty("buildings");
        int Sum(JsonElement planet, string list)
        {
            return planet.TryGetProperty(list, out var items) ? items.EnumerateArray().Sum(i => i.GetProperty("count").GetInt32()) : 0;
        }
        Assert.All(buildings.GetProperty("planets").EnumerateArray(), p => Assert.Equal(
            p.GetProperty("after").GetInt32() - p.GetProperty("before").GetInt32(),
            Sum(p, "added") - Sum(p, "removed")));
        var (_, built, _) = await Call("whats_built", new() { ["save"] = complete[0] });
        Assert.Equal(built.GetProperty("planets").EnumerateArray().Sum(p => p.GetProperty("buildingCount").GetInt32()), buildings.GetProperty("after").GetInt32());
    }

    [Fact]
    public async Task CompareSaves_OfASaveWithItself_ChangesNothing()
    {
        var (isError, json, text) = await Call("compare_saves", new() { ["from"] = "newest", ["to"] = "newest" });

        Assert.False(isError, text);
        Assert.Equal(0, json.GetProperty("researchFinished").GetArrayLength());
        Assert.Equal(0, json.GetProperty("recipesUnlocked").GetArrayLength());
        Assert.Equal(0, json.GetProperty("production").GetArrayLength());
        var buildings = json.GetProperty("buildings");
        Assert.Equal(buildings.GetProperty("before").GetInt32(), buildings.GetProperty("after").GetInt32());
        Assert.Equal(0, buildings.GetProperty("planets").GetArrayLength());
    }

    private static string SaveWithMachines()
    {
        return Path.GetFileNameWithoutExtension(Machine.SaveWithMachines);
    }

    private static string NewestCompleteSave()
    {
        var newest = Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").Where(p => SaveHeaderReader.Read(p).Complete).MaxBy(File.GetLastWriteTimeUtc)!;
        return Path.GetFileNameWithoutExtension(newest);
    }

    [Fact]
    public async Task WhatsBuilt_ListsEachPlanetsBuildingsMachinesAndProduction()
    {
        var (isError, json, text) = await Call("whats_built", new() { ["save"] = SaveWithMachines() });

        Assert.False(isError, text);
        var planets = json.GetProperty("planets").EnumerateArray().ToList();
        Assert.NotEmpty(planets);
        var home = planets[0];
        Assert.Equal(home.GetProperty("buildings").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()), home.GetProperty("buildingCount").GetInt32());
        Assert.Contains(home.GetProperty("machines").EnumerateArray(), m => m.GetProperty("recipe").ValueKind == JsonValueKind.String
            && m.GetProperty("fullSpeedPerMinute").GetArrayLength() > 0);
        Assert.NotEmpty(home.GetProperty("production").EnumerateArray());
        Assert.Contains(home.GetProperty("machines").EnumerateArray(), m => m.TryGetProperty("madeShareOfFullSpeed", out var share) && share.GetDouble() >= 0);
        // Planets are listed by how much stands on them.
        var counts = planets.Select(p => p.GetProperty("buildingCount").GetInt32()).ToList();
        Assert.Equal(counts.OrderDescending(), counts);
    }

    [Fact]
    public async Task WhatsBuilt_ForOnePlanet_ShowsOnlyThatPlanet()
    {
        var (_, all, _) = await Call("whats_built", new() { ["save"] = SaveWithMachines() });
        var id = all.GetProperty("planets")[0].GetProperty("planet").GetInt32();

        var (isError, json, text) = await Call("whats_built", new() { ["save"] = SaveWithMachines(), ["planet"] = id });

        Assert.False(isError, text);
        var planet = Assert.Single(json.GetProperty("planets").EnumerateArray());
        Assert.Equal(id, planet.GetProperty("planet").GetInt32());
    }

    [Fact]
    public async Task WhatsBuilt_OnAPlanetWithoutAFactory_NamesThePlanetsThatHaveOne()
    {
        var (isError, _, text) = await Call("whats_built", new() { ["save"] = NewestCompleteSave(), ["planet"] = 9999 });

        Assert.True(isError);
        Assert.Contains("has no factory on planet 9999", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stock_AddsUpWhatIsCarriedStoredAndInStations()
    {
        var (isError, json, text) = await Call("stock", new() { ["save"] = SaveWithMachines() });

        Assert.False(isError, text);
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(items);
        Assert.All(items, i => Assert.Equal(
            i.GetProperty("carried").GetInt64() + i.GetProperty("stored").GetInt64() + i.GetProperty("inStations").GetInt64(),
            i.GetProperty("total").GetInt64()));
        Assert.Contains(items, i => i.GetProperty("carried").GetInt64() > 0);
        Assert.False(json.TryGetProperty("paste", out _));
    }

    [Fact]
    public async Task Stock_WithABlueprint_SaysWhatIsShortToPasteIt()
    {
        var (_, inspected, _) = await Call("inspect_blueprint", new() { ["path"] = "Circuits 360.txt" });
        var cost = inspected.GetProperty("report").GetProperty("buildCost").EnumerateArray().ToDictionary(c => c.GetProperty("item").GetString()!, c => c.GetProperty("count").GetInt32());

        var (isError, json, text) = await Call("stock", new() { ["save"] = NewestCompleteSave(), ["path"] = "Circuits 360.txt" });

        Assert.False(isError, text);
        var paste = json.GetProperty("paste");
        var needs = paste.GetProperty("needs").EnumerateArray().ToList();
        Assert.Equal(cost, needs.ToDictionary(n => n.GetProperty("item").GetString()!, n => n.GetProperty("needed").GetInt32()));
        Assert.All(needs, n => Assert.Equal(Math.Max(0, n.GetProperty("needed").GetInt64() - n.GetProperty("carried").GetInt64()), n.GetProperty("short").GetInt64()));
        Assert.Equal(needs.All(n => n.GetProperty("short").GetInt64() == 0), paste.GetProperty("carriedEnough").GetBoolean());
    }

    [Fact]
    public async Task PlanOpening_GoesFromANewGameToBlueAndRedScience()
    {
        var (isError, json, text) = await Call("plan_opening", new());

        Assert.False(isError, text);
        var plan = json.GetProperty("plan");
        var steps = plan.GetProperty("steps").EnumerateArray().ToList();
        Assert.Equal("Electromagnetism", steps[0].GetProperty("name").GetString());
        Assert.StartsWith("Energy Matrix line", steps[^1].GetProperty("name").GetString(), StringComparison.Ordinal);
        Assert.Equal(["Electromagnetic Matrix", "Energy Matrix"], plan.GetProperty("finish").EnumerateArray().Select(f => f.GetProperty("item").GetString()));
        Assert.True(plan.GetProperty("minutes").GetDouble() > 0);
        Assert.NotEmpty(plan.GetProperty("assumptions").EnumerateArray());
    }

    [Fact]
    public async Task PlanOpening_NamesAnUnknownFinishItem()
    {
        var (isError, _, text) = await Call("plan_opening", new() { ["finish"] = new[] { "Moon Cheese" } });

        Assert.True(isError);
        Assert.Contains("Moon Cheese", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlanPower_ListsGeneratorsAndFuels()
    {
        var (isError, json, text) = await Call("plan_power", new() { ["megawatts"] = 60.0 });

        Assert.False(isError, text);
        var options = json.GetProperty("options").EnumerateArray().ToList();
        var coal = options.Single(o => o.GetProperty("generator").GetString() == "Thermal Power Plant" && o.TryGetProperty("fuel", out var f) && f.GetString() == "Coal");
        Assert.Equal(28, coal.GetProperty("count").GetInt32());
        Assert.Contains(options, o => o.GetProperty("generator").GetString() == "Wind Turbine" && o.GetProperty("count").GetInt32() == 200);
    }

    [Fact]
    public async Task PlanPower_WithASave_ListsOnlyWhatItCanBuildAndWhatFuelItMakes()
    {
        var (isError, json, text) = await Call("plan_power", new() { ["megawatts"] = 20.0, ["save"] = SaveWithMachines() });

        Assert.False(isError, text);
        Assert.True(json.GetProperty("powerMW").GetProperty("generated").GetDouble() > 0);
        var options = json.GetProperty("options").EnumerateArray().ToList();
        Assert.NotEmpty(options);
        Assert.All(options.Where(o => o.TryGetProperty("fuel", out _)), o => Assert.True(o.GetProperty("saveMakesPerMinute").GetDouble() >= 0));
    }

    [Fact]
    public async Task PlanPower_WithAFuelNoGeneratorBurns_IsNamed()
    {
        var (isError, _, text) = await Call("plan_power", new() { ["megawatts"] = 10.0, ["fuel"] = "Iron Ore" });

        Assert.True(isError);
        Assert.Contains("No generator burns Iron Ore", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProductionRates_NamesAWindowThatIsNotOne()
    {
        var (isError, _, text) = await Call("production_rates", new() { ["window"] = "fortnight" });

        Assert.True(isError);
        Assert.Contains("\"fortnight\" is not a window", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlanGoal_WithASaveThatIsNotThere_IsNamed()
    {
        var (isError, _, text) = await Call("plan_goal", new()
        {
            ["targets"] = new[] { new { item = "Iron Ingot", perMinute = 60 } },
            ["save"] = "no-such-save",
        });

        Assert.True(isError);
        Assert.Contains("No save named \"no-such-save\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlanGoal_NamesAnUnknownItem()
    {
        var (isError, _, text) = await Call("plan_goal", new() { ["targets"] = new[] { new { item = "Unobtainium", perMinute = 1 } } });

        Assert.True(isError);
        Assert.Contains("No item is named \"Unobtainium\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMissingSetting_StopsTheServerAtStartWithItsName()
    {
        var start = new ProcessStartInfo("dotnet", [ServerFixture.ServerDll])
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
        };
        foreach (var (name, value) in ServerFixture.Environment())
        {
            start.Environment[name] = value;
        }
        start.Environment.Remove("DSP_GAME_DATA");

        using var process = Process.Start(start)!;
        var error = await process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("DSP_GAME_DATA is not set", error, StringComparison.Ordinal);
    }
}
