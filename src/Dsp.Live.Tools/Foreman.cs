using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Works the factory the way a player does with their own hands: takes what machines have made to the
    /// storage boxes, and brings machines, labs and generators what they need from them. It makes nothing
    /// and loses nothing; every item it moves was mined or made.
    /// </summary>
    internal sealed class Foreman : MonoBehaviour
    {
        private const int RoundTicks = 30;
        private const int FuelPortion = 5;
        private const int AmmoPortion = 5;
        private const int MatrixPoints = 3600;

        /// <summary>What a loop of belts holds in front of a fractionator.</summary>
        private const int FractionatorPortion = 40;

        /// <summary>What one spray coater on the fastest belt sprays between two rounds: 30 items a second.</summary>
        private const int CoaterPortion = 15;

        private const int SprayCoater = 2313;

        private static Foreman? _instance;

        private long _lastRound;
        private Stock? _stock;

        /// <summary>The proliferator in use, the sprays left in it, and what the coaters can still spray this round.</summary>
        private (int Ability, int Sprays) _can;
        private int _coating;

        /// <summary>The foreman; it starts work when it is first asked for.</summary>
        public static Foreman Instance
        {
            get
            {
                if (_instance == null)
                {
                    var holder = new GameObject("Dsp.Live.Foreman");
                    DontDestroyOnLoad(holder);
                    _instance = holder.AddComponent<Foreman>();
                }
                return _instance;
            }
        }

        public bool Working { get; set; }

        /// <summary>How many of an item the boxes hold at most; what makes it is left alone beyond that.</summary>
        public Dictionary<int, int> Limits { get; } = new Dictionary<int, int>();

        /// <summary>How many of an item machines leave in the boxes, for building.</summary>
        public Dictionary<int, int> Keep { get; } = new Dictionary<int, int>();

        /// <summary>What is fed before anything else while it is short of its limit, first choice first.</summary>
        public List<int> First { get; } = new List<int>();

        public int DefaultLimit { get; set; } = 400;

        /// <summary>What generators burn, first choice first, each only while the boxes hold more than its number.</summary>
        public List<(int Item, int Above)> Fuels { get; } = new List<(int Item, int Above)>();

        /// <summary>What turrets fire, first choice first.</summary>
        public List<int> Ammo { get; } = new List<int>();

        /// <summary>What to research, in order.</summary>
        public List<int> Research { get; } = new List<int>();

        /// <summary>The proliferators to spray with, first choice first.</summary>
        public List<int> Spray { get; } = new List<int>();

        /// <summary>What is made from sprayed ingredients.</summary>
        public HashSet<int> Sprayed { get; } = new HashSet<int>();

        public string? Problem { get; private set; }

        public static void Stop()
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        public int Limit(int item)
        {
            return Limits.TryGetValue(item, out var limit) ? limit : DefaultLimit;
        }

        private void Update()
        {
            if (!Working || GameMain.data == null || GameMain.mainPlayer == null || DSPGame.IsMenuDemo || !GameMain.isRunning)
            {
                return;
            }
            // A save that was just loaded can be earlier than the last round.
            var since = GameMain.gameTick - _lastRound;
            if (since >= 0 && since < RoundTicks)
            {
                return;
            }
            _lastRound = GameMain.gameTick;
            try
            {
                Round();
                Problem = null;
            }
            catch (Exception e)
            {
                // A round that fails must not stop the game's frame; the foreman tool shows what went wrong.
                Problem = e.ToString();
            }
        }

        private void Round()
        {
            _stock = Stock.Read();
            NextResearch();
            if (_stock.Boxes == 0)
            {
                return;
            }
            _coating = CoaterPortion * _stock.InBoxes(SprayCoater);
            var hungry = new List<(double Filled, PlanetFactory Factory, int Id, bool Lab)>();
            foreach (var factory in GameMain.data.factories.Where(f => f != null))
            {
                Collect(factory, hungry);
                FeedFractionators(factory);
            }
            foreach (var machine in hungry.OrderBy(h => h.Filled))
            {
                if (machine.Lab)
                {
                    ref var lab = ref machine.Factory.factorySystem.labPool[machine.Id];
                    Feed(lab.recipeExecuteData, lab.served, lab.incServed, Math.Max(lab.speed, lab.speedOverride));
                }
                else
                {
                    ref var assembler = ref machine.Factory.factorySystem.assemblerPool[machine.Id];
                    Feed(assembler.recipeExecuteData, assembler.served, assembler.incServed, Math.Max(assembler.speed, assembler.speedOverride));
                }
            }
            foreach (var factory in GameMain.data.factories.Where(f => f != null))
            {
                FeedLabs(factory);
                FeedGenerators(factory);
                FeedLaunchers(factory);
                FeedTurrets(factory);
            }
            FuelMecha();
        }

        /// <summary>Brings in what the machines of a planet made, and notes which of them should go on.</summary>
        private void Collect(PlanetFactory factory, List<(double Filled, PlanetFactory Factory, int Id, bool Lab)> hungry)
        {
            var system = factory.factorySystem;
            for (var i = 1; i < system.minerCursor; i++)
            {
                ref var miner = ref system.minerPool[i];
                if (miner.id == i && miner.productCount > 0)
                {
                    miner.productCount -= Store(miner.productId, miner.productCount, Limit(miner.productId));
                }
            }
            for (var i = 1; i < system.assemblerCursor; i++)
            {
                ref var assembler = ref system.assemblerPool[i];
                if (assembler.id == i && assembler.recipeId > 0)
                {
                    var filled = CollectFrom(assembler.recipeExecuteData, assembler.produced);
                    if (filled < 1)
                    {
                        hungry.Add((filled, factory, i, false));
                    }
                }
            }
            for (var i = 1; i < system.labCursor; i++)
            {
                ref var lab = ref system.labPool[i];
                if (lab.id == i && lab.matrixMode)
                {
                    var filled = CollectFrom(lab.recipeExecuteData, lab.produced);
                    if (filled < 1)
                    {
                        hungry.Add((filled, factory, i, true));
                    }
                }
            }
            var power = factory.powerSystem;
            for (var i = 1; i < power.genCursor; i++)
            {
                ref var generator = ref power.genPool[i];
                if (generator.id == i && generator.productId > 0 && generator.productCount >= 1)
                {
                    generator.productCount -= Store(generator.productId, (int)generator.productCount, Limit(generator.productId));
                }
            }
        }

        /// <summary>
        /// Empties a machine's output and returns how full the boxes are of the product they have least of.
        /// A machine with two products goes on while one is short, so the other may go over its limit.
        /// One that gives back an ingredient is there for that one alone, and while it is short counts as emptier
        /// than any other: it needs its portion to start at all. What is to come first counts as emptier in that order.
        /// </summary>
        private double CollectFrom(RecipeExecuteData recipe, int[] produced)
        {
            var returned = recipe.products
                .Intersect(recipe.requires)
                .ToList();
            var filled = double.MaxValue;
            foreach (var product in returned.Count > 0 ? returned : recipe.products.AsEnumerable())
            {
                filled = Math.Min(filled, _stock!.InBoxes(product) / (double)Math.Max(Limit(product), 1));
            }
            for (var p = 0; p < recipe.products.Length; p++)
            {
                if (produced[p] > 0)
                {
                    var limit = Limit(recipe.products[p]) * (recipe.products.Length > 1 ? 3 : 1);
                    produced[p] -= Store(recipe.products[p], produced[p], limit);
                }
            }
            if (filled >= 1)
            {
                return filled;
            }
            if (returned.Count > 0)
            {
                return filled - First.Count - 1;
            }
            var place = First.FindIndex(recipe.products.Contains);
            return place < 0 ? filled : filled - First.Count + place;
        }

        private int Store(int item, int count, int limit)
        {
            var room = Math.Min(count, limit - _stock!.InBoxes(item));
            return room > 0 ? _stock.PutInBoxes(item, room) : 0;
        }

        private int Spare(int item)
        {
            Keep.TryGetValue(item, out var keep);
            return _stock!.InBoxes(item) - keep;
        }

        /// <summary>
        /// Sprays items the way spray coaters do, and returns the points they get together. Proliferators are used up,
        /// and no more is sprayed than the coaters in the boxes can.
        /// </summary>
        private int SprayOn(int count)
        {
            var points = 0;
            for (var i = 0; i < count && _coating > 0; i++)
            {
                if (_can.Sprays == 0)
                {
                    var proliferator = Spray.FirstOrDefault(p => Spare(p) > 0);
                    if (proliferator == 0)
                    {
                        break;
                    }
                    _stock!.TakeFromBoxes(proliferator, 1);
                    var proto = LDB.items.Select(proliferator);
                    _can = (proto.Ability, proto.HpMax);
                }
                _can.Sprays--;
                _coating--;
                points += _can.Ability;
            }
            return points;
        }

        private void Feed(RecipeExecuteData recipe, int[] served, int[] points, int speed)
        {
            var sprayed = recipe.productive && recipe.products.Any(Sprayed.Contains);
            // Enough for the crafts of two rounds and one more, so a fast machine never waits for a round.
            var crafts = 2 + (int)Math.Ceiling(2.0 * RoundTicks * speed / recipe.timeSpend);
            for (var i = 0; i < recipe.requires.Length; i++)
            {
                var item = recipe.requires[i];
                var wanted = Math.Min((recipe.requireCounts[i] * crafts) - served[i], Spare(item));
                if (wanted > 0)
                {
                    var taken = _stock!.TakeFromBoxes(item, wanted);
                    served[i] += taken;
                    points[i] += sprayed ? SprayOn(taken) : 0;
                }
            }
        }

        private void FeedLabs(PlanetFactory factory)
        {
            var system = factory.factorySystem;
            var tech = LDB.techs.Select(GameMain.data.history.currentTech);
            if (tech == null)
            {
                return;
            }
            for (var i = 1; i < system.labCursor; i++)
            {
                ref var lab = ref system.labPool[i];
                if (lab.id != i || !lab.researchMode)
                {
                    continue;
                }
                for (var m = 0; m < LabComponent.matrixIds.Length; m++)
                {
                    var matrix = LabComponent.matrixIds[m];
                    if (!tech.Items.Contains(matrix) || lab.matrixServed[m] >= 2 * MatrixPoints)
                    {
                        continue;
                    }
                    var wanted = Math.Min(3, Spare(matrix));
                    if (wanted > 0)
                    {
                        var taken = _stock!.TakeFromBoxes(matrix, wanted);
                        lab.matrixServed[m] += taken * MatrixPoints;
                        lab.matrixIncServed[m] += SprayOn(taken) * MatrixPoints;
                    }
                }
            }
        }

        /// <summary>
        /// Takes what fractionators made, and turns what went through them back to the front, as a loop of belts does,
        /// topped up from the boxes while there is room for more of what they make.
        /// </summary>
        private void FeedFractionators(PlanetFactory factory)
        {
            var system = factory.factorySystem;
            for (var i = 1; i < system.fractionatorCursor; i++)
            {
                ref var fractionator = ref system.fractionatorPool[i];
                if (fractionator.id != i)
                {
                    continue;
                }
                if (fractionator.fluidId == 0)
                {
                    fractionator.SetRecipe(RecipeProto.fractionatorRecipes[0].Items[0], factory.entitySignPool);
                }
                var limit = Limit(fractionator.productId);
                fractionator.productOutputCount -= Store(fractionator.productId, fractionator.productOutputCount, limit);
                fractionator.fluidInputCount += fractionator.fluidOutputCount;
                fractionator.fluidOutputCount = 0;
                var wanted = Math.Min(FractionatorPortion - fractionator.fluidInputCount, Spare(fractionator.fluidId));
                if (wanted > 0 && _stock!.InBoxes(fractionator.productId) < limit)
                {
                    fractionator.fluidInputCount += _stock.TakeFromBoxes(fractionator.fluidId, wanted);
                }
                fractionator.fluidInputCargoCount = fractionator.fluidInputCount;
            }
        }

        private void FeedGenerators(PlanetFactory factory)
        {
            var power = factory.powerSystem;
            for (var i = 1; i < power.genCursor; i++)
            {
                ref var generator = ref power.genPool[i];
                if (generator.id != i || generator.fuelMask == 0 || generator.fuelCount >= FuelPortion)
                {
                    continue;
                }
                foreach (var (fuel, above) in Fuels)
                {
                    var fits = (LDB.items.Select(fuel).FuelType & generator.fuelMask) != 0 && (generator.fuelCount == 0 || generator.fuelId == fuel);
                    if (!fits || _stock!.InBoxes(fuel) < above + FuelPortion)
                    {
                        continue;
                    }
                    var taken = _stock!.TakeFromBoxes(fuel, FuelPortion);
                    if (generator.fuelCount == 0)
                    {
                        generator.SetNewFuel(fuel, (short)taken, 0);
                    }
                    else
                    {
                        generator.fuelCount += (short)taken;
                    }
                    break;
                }
            }
        }

        private void FeedLaunchers(PlanetFactory factory)
        {
            var system = factory.factorySystem;
            for (var i = 1; i < system.ejectorCursor; i++)
            {
                ref var ejector = ref system.ejectorPool[i];
                if (ejector.id == i && ejector.bulletCount < 10 && Spare(ejector.bulletId) > 0)
                {
                    ejector.bulletCount += _stock!.TakeFromBoxes(ejector.bulletId, Math.Min(10, Spare(ejector.bulletId)));
                }
            }
            for (var i = 1; i < system.siloCursor; i++)
            {
                ref var silo = ref system.siloPool[i];
                if (silo.id == i && silo.bulletCount < 4 && Spare(silo.bulletId) > 0)
                {
                    silo.bulletCount += _stock!.TakeFromBoxes(silo.bulletId, Math.Min(4, Spare(silo.bulletId)));
                }
            }
        }

        private void FeedTurrets(PlanetFactory factory)
        {
            var turrets = factory.defenseSystem.turrets;
            for (var i = 1; i < turrets.cursor; i++)
            {
                ref var turret = ref turrets.buffer[i];
                if (turret.id != i || turret.itemCount >= AmmoPortion)
                {
                    continue;
                }
                foreach (var ammo in Ammo)
                {
                    var fits = LDB.items.Select(ammo).AmmoType == turret.ammoType && (turret.itemCount == 0 || turret.itemId == ammo);
                    if (!fits || Spare(ammo) < AmmoPortion)
                    {
                        continue;
                    }
                    var taken = (short)_stock!.TakeFromBoxes(ammo, AmmoPortion);
                    if (turret.itemCount == 0)
                    {
                        turret.SetNewItem(ammo, taken, 0);
                    }
                    else
                    {
                        turret.itemCount += taken;
                    }
                    break;
                }
            }
        }

        /// <summary>Keeps some fuel in the mecha's core, from the boxes.</summary>
        private void FuelMecha()
        {
            var reactor = GameMain.mainPlayer.mecha.reactorStorage;
            if (reactor.grids.Any(g => g.count > 0))
            {
                return;
            }
            var best = Fuels
                .Where(f => _stock!.InBoxes(f.Item) >= 20)
                .OrderByDescending(f => LDB.items.Select(f.Item).ReactorInc);
            foreach (var (fuel, _) in best)
            {
                reactor.AddItem(fuel, _stock!.TakeFromBoxes(fuel, 20), 0, out _, false);
                return;
            }
        }

        private void NextResearch()
        {
            var history = GameMain.data.history;
            if (history.techQueueLength >= 3)
            {
                return;
            }
            foreach (var tech in Research)
            {
                if (!history.TechUnlocked(tech) && !history.TechInQueue(tech) && history.CanEnqueueTech(tech))
                {
                    history.EnqueueTech(tech);
                    return;
                }
            }
        }
    }
}
