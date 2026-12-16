using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Plays on its own: a foreman that carries items between boxes and machines, placing by itself, and making what is asked for.</summary>
    public static class AutomationTools
    {
        [LiveTool("foreman", "The foreman carries items by itself, twice a second: from miners and machines to the storage boxes, and from them to machines, labs, generators, launchers and turrets, on every planet. It moves only what was mined or made. Changes what is given and leaves the rest; answers with its settings.")]
        public static object SetForeman(
            [Arg("Whether it works")] bool? working = null,
            [Arg("Most of each item in the boxes, by name; what makes it waits beyond that. {\"Iron Ingot\": 1000}")] JObject? limits = null,
            [Arg("How many of each item to leave in the boxes for building, by name")] JObject? keep = null,
            [Arg("The limit of every other item")] int? defaultLimit = null,
            [Arg("What generators and the mecha burn, first choice first, and how many of it must stay in the boxes: {\"Hydrogen\": 300, \"Coal\": 0}; replaces the list")] JObject? fuels = null,
            [Arg("What turrets fire, first choice first; replaces the list")] string[]? ammo = null,
            [Arg("What to research, in order, by name or id; replaces the list")] string[]? research = null,
            [Arg("What to feed before anything else while there is less of it than its limit, first choice first; replaces the list")] string[]? first = null,
            [Arg("Proliferators to spray with, first choice first: they are used up, and each spray coater in the boxes sprays 30 items a second; replaces the list")] string[]? spray = null,
            [Arg("What to make from sprayed ingredients; matrices for research are sprayed too. Replaces the list")] string[]? sprayed = null)
        {
            var foreman = Foreman.Instance;
            foreman.DefaultLimit = defaultLimit ?? foreman.DefaultLimit;
            Merge(foreman.Limits, limits);
            Merge(foreman.Keep, keep);
            Replace(foreman.Fuels, fuels?.Properties().Select(f => (Here.Item(f.Name).ID, f.Value.Value<int>())));
            Replace(foreman.Ammo, ammo?.Select(a => Here.Item(a).ID));
            Replace(foreman.Research, research?.Select(r => Here.Tech(r).ID));
            Replace(foreman.First, first?.Select(f => Here.Item(f).ID));
            Replace(foreman.Spray, spray?.Select(p => Here.Item(p).ID));
            if (sprayed != null)
            {
                foreman.Sprayed.Clear();
                foreman.Sprayed.UnionWith(sprayed.Select(s => Here.Item(s).ID));
            }
            foreman.Working = working ?? foreman.Working;
            return new
            {
                foreman.Working,
                foreman.Problem,
                foreman.DefaultLimit,
                limits = foreman.Limits.ToDictionary(l => Here.ItemName(l.Key), l => l.Value),
                keep = foreman.Keep.ToDictionary(k => Here.ItemName(k.Key), k => k.Value),
                fuels = foreman.Fuels.ToDictionary(f => Here.ItemName(f.Item), f => f.Above),
                ammo = foreman.Ammo.Select(Here.ItemName),
                research = foreman.Research.Select(r => LDB.techs.Select(r).name),
                first = foreman.First.Select(Here.ItemName),
                spray = foreman.Spray.Select(Here.ItemName),
                sprayed = foreman.Sprayed.Select(Here.ItemName),
            };
        }

        [LiveTool("overview", "The whole factory in one answer: what the boxes hold and the player carries, machines by what they make and how many of them work, power, research and what is being crafted by hand.")]
        public static object Overview()
        {
            var data = Here.Data;
            var stock = Stock.Read();
            var player = data.mainPlayer;
            return new
            {
                hours = GameMain.gameTick / 216000.0,
                planet = data.localPlanet?.id,
                energyPercent = Here.EnergyPercent(player),
                foremanWorking = Foreman.Instance.Working,
                foremanProblem = Foreman.Instance.Problem,
                boxes = stock.Boxes,
                freeSlots = stock.FreeSlots,
                stock = Here.Count(stock.Boxed.Select(b => (b.Key, b.Value))),
                carried = Here.Contents(player.package),
                crafting = player.mecha.forge.tasks
                    .Where(t => t.parentTaskIndex < 0)
                    .Select(t => new { recipe = LDB.recipes.Select(t.recipeId).name, t.count }),
                research = data.history.techQueue.Where(t => t > 0).Select(t => ResearchTools.Progress(data.history, t)),
                planets = data.factories.Where(f => f != null).Select(Factory),
            };
        }

        [LiveTool("place", "Builds a number of the same machine, box or generator near a place, each where the game allows it, and puts up power towers as the grid must grow. Every building is paid for from what the player carries and the boxes hold; it stops when that runs out.")]
        public static IEnumerator Place(
            [Arg("The building's item name or id")] string item,
            [Arg("How many")] int count,
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude,
            [Arg("What they make, by recipe name or id")] string? recipe = null,
            [Arg("How far from the place, in metres")] double within = 60,
            [Arg("The power tower to use")] string tower = "Tesla Tower")
        {
            var factory = Here.LocalFactory();
            var proto = Building(item);
            using var placer = new Placer(factory);
            var centre = Here.Ground(factory.planet, latitude, longitude);
            yield return placer.Near(proto, recipe == null ? 0 : Here.Recipe(recipe).ID, count, centre, (float)within, Building(tower));
            yield return new Answer(Report(proto, placer));
        }

        [LiveTool("place_miners", "Builds mining machines or oil extractors on an ore near a place, each where it covers the most veins, and connects them to the power grid with towers. Every building is paid for from what the player carries and the boxes hold.")]
        public static IEnumerator PlaceMiners(
            [Arg("The ore, by item name or id")] string ore,
            [Arg("How many")] int count,
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude,
            [Arg("How far from the place, in metres")] double within = 40,
            [Arg("The machine")] string miner = "Mining Machine",
            [Arg("The power tower to use")] string tower = "Tesla Tower")
        {
            var factory = Here.LocalFactory();
            var proto = Building(miner);
            using var placer = new Placer(factory);
            var centre = Here.Ground(factory.planet, latitude, longitude);
            yield return placer.OnOre(proto, Here.Item(ore).ID, count, centre, (float)within, Building(tower));
            var veins = placer.Built.Select(id => factory.factorySystem.minerPool[factory.entityPool[id].minerId].veinCount);
            yield return new Answer(Report(proto, placer, veins));
        }

        [LiveTool("connect_power", "Puts up power towers from the nearest grid until the places of these buildings have power.")]
        public static IEnumerator ConnectPower(
            [Arg("Ids from buildings, on the planet the player is on")] int[] ids,
            [Arg("The power tower to use")] string tower = "Tesla Tower")
        {
            var factory = Here.LocalFactory();
            var proto = Building(tower);
            using var placer = new Placer(factory);
            foreach (var id in ids)
            {
                BuildingTools.CheckEntity(factory, id);
                yield return placer.Reach(factory.entityPool[id].pos, proto);
            }
            yield return new Answer(Report(proto, placer));
        }

        [LiveTool("make", "Crafts an item in the mecha, taking what it needs out of the storage boxes first; parts that are missing are crafted too. Says what is missing when it can't.")]
        public static object Make(
            [Arg("The item's name or id")] string item,
            [Arg("How many")] int count)
        {
            var proto = Here.Item(item);
            var recipe = HandRecipe(proto.ID) ?? throw new ToolException($"{proto.name} isn't made by hand, or its research isn't done");
            var crafts = (int)Math.Ceiling(count / (double)Yield(recipe, proto.ID));
            var needs = new Dictionary<int, int>();
            var missing = new Dictionary<int, int>();
            var stock = Stock.Read();
            foreach (var (input, each) in Inputs(recipe))
            {
                Gather(stock, input, each * crafts, needs, missing);
            }
            if (missing.Count > 0)
            {
                throw new ToolException($"Missing for {count} {proto.name}: {string.Join(", ", missing.Select(m => $"{m.Value} {Here.ItemName(m.Key)}"))}");
            }
            foreach (var need in needs)
            {
                stock.Carry(need.Key, need.Value);
            }
            var forge = Here.Player.mecha.forge;
            if (!forge.TryAddTask(recipe.ID, crafts, false))
            {
                throw new ToolException($"The mecha can't make {count} {proto.name} with what it carries now; parts may be tied up in what it is already crafting");
            }
            forge.AddTask(recipe.ID, crafts);
            return new { making = proto.name, count = crafts * Yield(recipe, proto.ID), tasks = forge.tasks.Count };
        }

        [LiveUnload]
        public static void Unload()
        {
            Foreman.Stop();
        }

        /// <summary>Adds up what must be carried for a number of an item: the item itself as far as there is any, else the parts it is crafted from.</summary>
        private static void Gather(Stock stock, int item, int count, Dictionary<int, int> needs, Dictionary<int, int> missing)
        {
            needs.TryGetValue(item, out var claimed);
            var here = Math.Min(count, Math.Max(stock.Total(item) - claimed, 0));
            if (here > 0)
            {
                needs[item] = claimed + here;
            }
            var left = count - here;
            if (left == 0)
            {
                return;
            }
            var recipe = HandRecipe(item);
            if (recipe == null)
            {
                missing.TryGetValue(item, out var sum);
                missing[item] = sum + left;
                return;
            }
            var crafts = (int)Math.Ceiling(left / (double)Yield(recipe, item));
            foreach (var (input, each) in Inputs(recipe))
            {
                Gather(stock, input, each * crafts, needs, missing);
            }
        }

        private static RecipeProto? HandRecipe(int item)
        {
            var recipe = LDB.items.Select(item).handcraft;
            return recipe != null && Here.Data.history.RecipeUnlocked(recipe.ID) ? recipe : null;
        }

        private static int Yield(RecipeProto recipe, int item)
        {
            return recipe.ResultCounts[Array.IndexOf(recipe.Results, item)];
        }

        private static IEnumerable<(int Item, int Count)> Inputs(RecipeProto recipe)
        {
            return recipe.Items.Select((item, i) => (item, recipe.ItemCounts[i]));
        }

        private static ItemProto Building(string name)
        {
            var proto = Here.Item(name);
            return proto.CanBuild ? proto : throw new ToolException($"{proto.name} isn't a building");
        }

        private static object Report(ItemProto item, Placer placer, IEnumerable<int>? veins = null)
        {
            return new
            {
                item = item.name,
                built = placer.Built,
                veins,
                towers = placer.Towers,
                stopped = placer.Short,
                placesRefused = placer.Objections,
            };
        }

        /// <summary>What a mining machine's first vein gives; the machine itself knows only once it has mined some.</summary>
        private static int Mined(PlanetFactory factory, MinerComponent miner)
        {
            return miner.productId > 0 || miner.veinCount == 0 ? miner.productId : factory.veinPool[miner.veins[0]].productId;
        }

        private static object Factory(PlanetFactory factory)
        {
            var system = factory.factorySystem;
            var machines = new SortedDictionary<string, (int All, int Working)>(StringComparer.Ordinal);
            void Count(string what, bool works)
            {
                machines.TryGetValue(what, out var sum);
                machines[what] = (sum.All + 1, sum.Working + (works ? 1 : 0));
            }
            foreach (var miner in system.minerPool.Take(system.minerCursor).Where(m => m.id > 0))
            {
                Count($"mining {Here.ItemName(Mined(factory, miner))}", miner.workstate == EWorkState.Running);
            }
            foreach (var assembler in system.assemblerPool.Take(system.assemblerCursor).Where(a => a.id > 0))
            {
                Count(assembler.recipeId > 0 ? LDB.recipes.Select(assembler.recipeId).name : "no recipe", assembler.replicating);
            }
            foreach (var lab in system.labPool.Take(system.labCursor).Where(l => l.id > 0))
            {
                Count(lab.matrixMode ? LDB.recipes.Select(lab.recipeId).name : lab.researchMode ? "research" : "lab with nothing to do", lab.replicating);
            }
            foreach (var ejector in system.ejectorPool.Take(system.ejectorCursor).Where(e => e.id > 0))
            {
                Count("launching sails", ejector.targetState == EjectorComponent.ETargetState.OK && ejector.bulletCount > 0);
            }
            foreach (var silo in system.siloPool.Take(system.siloCursor).Where(s => s.id > 0))
            {
                Count("launching rockets", silo.hasNode && silo.bulletCount > 0);
            }
            var nets = factory.powerSystem.netPool
                .Take(factory.powerSystem.netCursor)
                .Where(n => n != null && n.id > 0 && (n.consumers.Count > 0 || n.generators.Count > 0))
                .Select(n => $"{n.energyCapacity * 60 / 1e6:0.0} MW of {n.energyRequired * 60 / 1e6:0.0} MW needed, {n.generators.Count} generators, {n.consumers.Count} consumers");
            return new
            {
                id = factory.planetId,
                name = factory.planet.displayName,
                machines = machines.ToDictionary(m => m.Key, m => $"{m.Value.Working} of {m.Value.All}"),
                power = nets,
                darkFog = DarkFog(factory),
            };
        }

        /// <summary>The Dark Fog's bases on a planet and what they are doing to it; nothing when there are none.</summary>
        private static object? DarkFog(PlanetFactory factory)
        {
            var bases = factory.enemySystem.bases;
            var found = Enumerable
                .Range(1, Math.Max(bases.cursor - 1, 0))
                .Select(i => bases.buffer[i])
                .Where(b => b != null && b.id > 0)
                .Select(b => new
                {
                    latitude = Here.Latitude(factory.enemyPool[b.enemyId].pos),
                    longitude = Here.Longitude(factory.enemyPool[b.enemyId].pos),
                    b.evolve.level,
                    threat = $"{b.evolve.threat} of {b.evolve.maxThreat}",
                    attacking = b.hasAssaultingUnit,
                })
                .ToList();
            return found.Count == 0 ? null : found;
        }

        private static void Merge(Dictionary<int, int> into, JObject? changes)
        {
            foreach (var change in changes?.Properties() ?? Enumerable.Empty<JProperty>())
            {
                into[Here.Item(change.Name).ID] = change.Value.Value<int>();
            }
        }

        private static void Replace<T>(List<T> list, IEnumerable<T>? with)
        {
            if (with != null)
            {
                var items = with.ToList();
                list.Clear();
                list.AddRange(items);
            }
        }
    }
}
