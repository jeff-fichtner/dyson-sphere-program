using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>What the windows of single buildings set: filters, priorities, limits, switches, what they burn and what they watch.</summary>
    public static class MachineTools
    {
        private const int MostInMachine = 100;
        private const int MostAccumulators = 20;
        private const int Sides = 4;

        private static readonly string[] Comparisons = { "=", "!=", ">=", ">", "<=", "<" };

        private static readonly string[] Alarms = { "never", "fails", "passes", "blocked", "not blocked", "fails and blocked", "fails and not blocked" };

        [LiveTool("copy_settings", "Copies one building's settings onto others, as the game's copy and paste does: recipe, filter, switches, limits, a station's items and ranges, a turret's targets and more. The others are of a kind that takes them; stations and boxes must be the same item. Ids below zero are ones still waiting to be built.")]
        public static object CopySettings(
            [Arg("The building to copy from, from buildings")] int from,
            [Arg("The buildings to set")] int[] to,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0,
            [Arg("The planet they are copied from; the same one when left out")] int fromPlanet = 0)
        {
            var factory = Here.Factory(planet);
            var source = fromPlanet == 0 ? factory : Here.Factory(fromPlanet);
            BuildingTools.CheckObject(source, from);
            foreach (var id in to)
            {
                BuildingTools.CheckObject(factory, id);
            }
            var settings = BuildingParameters.zero;
            if (!settings.CopyFromFactoryObject(from, source, false))
            {
                throw new ToolException($"{from} has no settings to copy");
            }
            return to
                .Select(id =>
                {
                    var set = settings.CanPasteToFactoryObject(id, factory) && settings.PasteToFactoryObject(id, factory);
                    if (set && id > 0)
                    {
                        factory.EntityAutoReplenishIfNeeded(id, default);
                    }
                    return new { id, set, why = set ? null : "it is set so already, is another kind of building, or its recipe isn't researched" };
                })
                .ToList();
        }

        [LiveTool("machine", "Changes how assemblers, labs and other machines work: whether proliferator makes more products or more speed, and whether the game warns when the building stands still.")]
        public static object Machine(
            [Arg("Ids from buildings")] int[] ids,
            [Arg("With proliferated materials: products or speed")] string? boost = null,
            [Arg("True shows the building's alarm on the screen when it has a problem")] bool? alarm = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var system = factory.factorySystem;
            var forSpeed = boost == null ? (bool?)null : Choice("boost", boost, "products", "speed") == 1;
            foreach (var id in ids)
            {
                BuildingTools.CheckEntity(factory, id);
                var entity = factory.entityPool[id];
                if (forSpeed != null && !(entity.assemblerId > 0 && system.assemblerPool[entity.assemblerId].recipeExecuteData?.productive == true)
                    && !(entity.labId > 0 && system.labPool[entity.labId].matrixMode))
                {
                    throw new ToolException($"{Here.ItemName(entity.protoId)} {id} can't make more products: that needs a recipe that allows it");
                }
            }
            foreach (var id in ids)
            {
                var entity = factory.entityPool[id];
                if (forSpeed is bool speed)
                {
                    if (entity.labId > 0)
                    {
                        system.labPool[entity.labId].forceAccMode = speed;
                        system.SyncLabForceAccMode(Here.Player, entity.labId);
                    }
                    else
                    {
                        system.assemblerPool[entity.assemblerId].forceAccMode = speed;
                    }
                }
                if (alarm == true)
                {
                    factory.EnableEntityWarning(id);
                }
                else if (alarm == false)
                {
                    factory.DisableEntityWarning(id);
                }
            }
            return ids
                .Select(id =>
                {
                    var entity = factory.entityPool[id];
                    var isSpeed = entity.labId > 0 ? system.labPool[entity.labId].forceAccMode : entity.assemblerId > 0 && system.assemblerPool[entity.assemblerId].forceAccMode;
                    return new { id, item = Here.ItemName(entity.protoId), boost = isSpeed ? "speed" : "products", alarm = entity.warningId > 0 };
                })
                .ToList();
        }

        [LiveTool("sorter_filter", "Sets which item sorters move. A sorter that holds another item puts it down first.")]
        public static object SorterFilter(
            [Arg("Ids of sorters, from buildings")] int[] ids,
            [Arg("The item's name or id; empty for any item")] string item,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var filter = item.Length == 0 ? 0 : Here.Item(item).ID;
            foreach (var id in ids)
            {
                Part(factory, id, e => e.inserterId, "a sorter");
            }
            foreach (var id in ids)
            {
                factory.factorySystem.inserterPool[factory.entityPool[id].inserterId].filter = filter;
                factory.entitySignPool[id].iconId0 = (uint)filter;
                factory.entitySignPool[id].iconType = filter > 0 ? 1u : 0u;
            }
            return new { set = ids.Length, filter = filter > 0 ? Here.ItemName(filter) : null };
        }

        [LiveTool("splitter", "Sets a splitter's priorities: the belt that is emptied first, the belt that is filled first, and the item that goes to that belt alone. Without a side it shows its belts.")]
        public static object Splitter(
            [Arg("The splitter's id, from buildings")] int id,
            [Arg("The side, 0 to 3, as this tool shows them")] int? side = null,
            [Arg("True gives the side priority over the others that run the same way, false takes it away")] bool priority = true,
            [Arg("For a belt out: only this item goes there, and nowhere else; by name or id")] string item = "",
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var pool = factory.cargoTraffic.splitterPool;
            var number = Part(factory, id, e => e.splitterId, "a splitter");
            if (side is int slot)
            {
                Exchange.Within("side", slot, 0, Sides - 1);
                var filter = item.Length == 0 ? 0 : Here.Item(item).ID;
                var belt = BeltAt(pool[number], slot);
                if (filter > 0 && (!priority || (belt > 0 && !IsOut(pool[number], belt))))
                {
                    throw new ToolException("An item is chosen only for the belt out that has priority");
                }
                pool[number].SetPriority(slot, priority, filter);
            }
            var splitter = pool[number];
            return new
            {
                id,
                sides = Enumerable.Range(0, Sides).Select(s =>
                {
                    var belt = BeltAt(splitter, s);
                    var isOut = belt > 0 && IsOut(splitter, belt);
                    var isFirst = belt > 0
                        ? isOut ? splitter.outPriority && splitter.output0 == belt : splitter.inPriority && splitter.input0 == belt
                        : (splitter.prioritySlotPresets & (1 << s)) != 0;
                    return new
                    {
                        side = s,
                        belt = belt > 0 ? factory.cargoTraffic.beltPool[belt].entityId : (int?)null,
                        runs = belt == 0 ? null : isOut ? "out" : "in",
                        priority = isFirst,
                        item = isFirst && isOut && splitter.outFilter > 0 ? Here.ItemName(splitter.outFilter) : null,
                    };
                }),
            };
        }

        [LiveTool("box", "Changes a storage box: how many of its slots belts and sorters may fill, which items its slots are kept for, and its order. What is left out stays.")]
        public static object Box(
            [Arg("The box's id, from buildings")] int id,
            [Arg("How many slots belts and sorters may fill, from the first on")] int? openSlots = null,
            [Arg("Keeps slots for this item, by name or id; empty frees them")] string? keepFor = null,
            [Arg("The first slot that keepFor is about, from 0")] int fromSlot = 0,
            [Arg("The last one; the box's last slot when left out")] int? toSlot = null,
            [Arg("True puts what it holds in order")] bool sort = false,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var storage = factory.factoryStorage.storagePool[Part(factory, id, e => e.storageId, "a storage box")];
            var last = toSlot ?? storage.size - 1;
            if (openSlots is int open)
            {
                Exchange.Within("openSlots", open, 0, storage.size);
            }
            Exchange.Within("fromSlot", fromSlot, 0, storage.size - 1);
            Exchange.Within("toSlot", last, fromSlot, storage.size - 1);
            var filter = string.IsNullOrEmpty(keepFor) ? 0 : Here.Item(keepFor!).ID;
            if (openSlots is int slots)
            {
                storage.SetBans(storage.size - slots);
            }
            var held = new List<int>();
            if (keepFor != null)
            {
                if (filter > 0)
                {
                    storage.type = EStorageType.Filtered;
                }
                for (var i = fromSlot; i <= last; i++)
                {
                    var grid = storage.grids[i];
                    if (filter > 0 && grid.itemId > 0 && grid.count > 0 && grid.itemId != filter)
                    {
                        held.Add(i);
                        continue;
                    }
                    storage.SetFilter(i, filter);
                }
                if (storage.grids.Take(storage.size).All(g => g.filter == 0))
                {
                    storage.type = EStorageType.Default;
                }
            }
            if (sort)
            {
                storage.Sort();
            }
            return new
            {
                id,
                slots = storage.size,
                openSlots = storage.size - storage.bans,
                keptFor = storage.grids
                    .Take(storage.size)
                    .Where(g => g.filter > 0)
                    .GroupBy(g => g.filter)
                    .ToDictionary(g => Here.ItemName(g.Key), g => g.Count()),
                leftOutForTheirContents = held,
                holds = Here.Contents(storage),
            };
        }

        [LiveTool("tank", "Opens or closes the way into and out of storage tanks.")]
        public static object Tank(
            [Arg("Ids of tanks, from buildings")] int[] ids,
            [Arg("True lets fluid in")] bool? input = null,
            [Arg("True lets fluid out")] bool? output = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var pool = factory.factoryStorage.tankPool;
            var tanks = ids
                .Select(id => (Id: id, Tank: Part(factory, id, e => e.tankId, "a tank")))
                .ToList();
            foreach (var (_, tank) in tanks)
            {
                if (input == true)
                {
                    pool[tank].SetInputSwitchOpen();
                }
                else if (input == false)
                {
                    pool[tank].SetInputSwitchClose();
                }
                if (output == true)
                {
                    pool[tank].SetOutputSwitchOpen();
                }
                else if (output == false)
                {
                    pool[tank].SetOutputSwitchClose();
                }
            }
            return tanks.Select(t => new
            {
                id = t.Id,
                input = pool[t.Tank].inputSwitch,
                output = pool[t.Tank].outputSwitch,
                fluid = pool[t.Tank].fluidId > 0 ? Here.ItemName(pool[t.Tank].fluidId) : null,
                count = pool[t.Tank].fluidCount,
            });
        }

        [LiveTool("belt_sign", "Puts an icon, and a number with it, onto a piece of belt, or takes them off.")]
        public static object BeltSign(
            [Arg("The belt's id, from buildings")] int id,
            [Arg("An item's name, or the number of any of the game's signs; empty takes the sign off")] string icon,
            [Arg("The number shown with it; 0 for none")] double number = 0,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            Part(factory, id, e => e.beltId, "a belt");
            var sign = Sign(icon);
            factory.cargoTraffic.SetBeltSignalIcon(id, sign);
            factory.cargoTraffic.SetBeltSignalNumber(id, (float)number);
            return new { id, icon = sign > 0 ? sign : (int?)null, number = factory.entitySignPool[id].count0 };
        }

        [LiveTool("reverse_belt", "Turns a whole belt round, from end to end, as the button in its window does. What doesn't fit on it any more goes to the player.")]
        public static object ReverseBelt([Arg("Any piece of the belt, by its id from buildings; on the planet the player is on")] int id)
        {
            var factory = Here.LocalFactory();
            var belt = Part(factory, id, e => e.beltId, "a belt");

            // The window holds the whole procedure and uses nothing of the screen for it.
            var window = (UIBeltWindow)FormatterServices.GetUninitializedObject(typeof(UIBeltWindow));
            window.factory = factory;
            window.player = Here.Player;
            Private.Set(window, typeof(UIBeltWindow), "_beltId", belt);
            Private.Set(window, typeof(UIBeltWindow), "_tmp_ids", new List<int>());
            Private.Set(window, typeof(UIBeltWindow), "_tmp_cargos", new List<CargoView>());
            window.OnReverseButtonClick(0);
            var path = factory.cargoTraffic.GetCargoPath(factory.cargoTraffic.beltPool[belt].segPathId);
            var ends = new[] { path.belts[0], path.belts[path.belts.Count - 1] }
                .Select(b => factory.cargoTraffic.beltPool[b].entityId)
                .ToArray();
            return new { pieces = path.belts.Count, runsFrom = ends[0], runsTo = ends[1] };
        }

        [LiveTool("load", "Sets what lies in a building that burns, shoots or uses up one thing: a generator's fuel, a ray receiver's graviton lens, a turret's ammunition, an energy exchanger's accumulators. Another item than before is swapped; what comes out goes to the player.")]
        public static object Load(
            [Arg("Ids from buildings, on the planet the player is on")] int[] ids,
            [Arg("The item's name or id")] string item,
            [Arg("How many should lie in each; 0 takes them out")] int count)
        {
            var factory = Here.LocalFactory();
            var proto = Here.Item(item);
            var slots = ids
                .Select(id => Slot(factory, id, proto))
                .ToList();
            foreach (var slot in slots)
            {
                Exchange.Within("count", count, 0, slot.Most);
            }
            if (count > 0 && Here.Player.package.GetItemCount(proto.ID) == 0 && slots.Any(s => !s.Holds(proto.ID)))
            {
                throw new ToolException($"The player carries no {proto.name}");
            }
            return slots
                .Select(s => new { id = s.Id, item = proto.name, holds = s.Fill(proto.ID, count), carried = Here.Player.package.GetItemCount(proto.ID) })
                .ToList();
        }

        [LiveTool("exchanger", "Sets energy exchangers to charge accumulators, discharge them, or stand by.")]
        public static object Exchanger(
            [Arg("Ids of energy exchangers, from buildings")] int[] ids,
            [Arg("charge, discharge or idle")] string mode,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var target = Choice("mode", mode, "discharge", "idle", "charge") - 1;
            var factory = Here.Factory(planet);
            var numbers = ids
                .Select(id => Part(factory, id, e => e.powerExcId, "an energy exchanger"))
                .ToList();
            foreach (var number in numbers)
            {
                factory.powerSystem.excPool[number].targetState = target;
            }
            return new { set = ids.Length, mode };
        }

        [LiveTool("station_output", "Chooses the item that a belt leaving a logistics station carries. A new belt out carries nothing until this is set.")]
        public static object StationOutput(
            [Arg("The station's id, from buildings")] int id,
            [Arg("The item's name or id, of one of its slots, or Space Warper; empty for nothing")] string item,
            [Arg("The belt's id, or the number of the place on the station where it leaves, 0 to 11")] int belt,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            const int WarperItem = 1210;
            const int Places = 12;
            var factory = Here.Factory(planet);
            var station = LogisticsTools.Of(factory, id);
            var place = Enumerable
                .Range(0, Places)
                .Where(p => At(p) == belt)
                .DefaultIfEmpty(belt < Places ? belt : -1)
                .First();
            if (place < 0 || place >= station.slots.Length || station.slots[place].dir != IODir.Output)
            {
                throw new ToolException($"No belt leaves the station there; belts out are at {string.Join(", ", station.slots.Select((s, i) => (s, i)).Where(s => s.s.dir == IODir.Output).Select(s => s.i))}");
            }
            var itemId = item.Length == 0 ? 0 : Here.Item(item).ID;
            var stored = Array.FindIndex(station.storage, s => itemId > 0 && s.itemId == itemId);
            if (stored < 0 && itemId == WarperItem && station.isStellar && Here.Data.history.logisticShipWarpDrive)
            {
                stored = station.storage.Length;
            }
            if (stored < 0 && itemId > 0)
            {
                throw new ToolException($"The station has no slot for {Here.ItemName(itemId)}");
            }
            station.slots[place].storageIdx = station.isVeinCollector ? 1 : stored + 1;
            return new
            {
                id,
                belts = station.slots
                    .Select((s, i) => (Slot: s, Place: i))
                    .Where(s => s.Slot.dir == IODir.Output)
                    .Select(s => new
                    {
                        place = s.Place,
                        belt = At(s.Place),
                        carries = s.Slot.storageIdx == 0 ? null : s.Slot.storageIdx > station.storage.Length ? Here.ItemName(WarperItem) : Here.ItemName(station.storage[s.Slot.storageIdx - 1].itemId),
                    }),
            };

            int At(int p)
            {
                factory.ReadObjectConn(id, p, out _, out var other, out _);
                return other;
            }
        }

        [LiveTool("traffic_monitor", "Sets a traffic monitor: how much it expects in how long, of which item, and when it warns. What is left out stays; without any, only shows it and what it counts.")]
        public static object Monitor(
            [Arg("The monitor's id, from buildings")] int id,
            [Arg("Over how many seconds it counts, 1 to 60")] double? seconds = null,
            [Arg("How many items in that time it compares with; at most 120 a second")] double? items = null,
            [Arg("How the count compares for it to pass: >=, >, <=, <, = or !=")] string? passesWhen = null,
            [Arg("The item it counts, by name or id; empty for every item")] string? item = null,
            [Arg("When its speaker sounds: never, fails, passes, blocked, not blocked, fails and blocked, fails and not blocked")] string? soundWhen = null,
            [Arg("When the game shows a warning: the same words")] string? warnWhen = null,
            [Arg("The warning's icon: an item's name or a sign's number")] string? warnIcon = null,
            [Arg("In sandbox mode: off, make items or destroy items on the belt")] string? spawn = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            const int Ticks = 60;
            const int BytesPerItem = 10;
            const int MostPerSecond = 120;
            var factory = Here.Factory(planet);
            var pool = factory.cargoTraffic.monitorPool;
            var number = Part(factory, id, e => e.monitorId, "a traffic monitor");
            var period = seconds ?? pool[number].curPeriodTickCount / (double)Ticks;
            Exchange.Within("seconds", period, 0, Ticks);
            var expected = items ?? Math.Min(pool[number].targetCargoBytes / (double)BytesPerItem, period * MostPerSecond);
            Exchange.Within("items", expected, 0, period * MostPerSecond);
            var comparison = passesWhen == null ? pool[number].passOperator : Choice("passesWhen", passesWhen, Comparisons);
            var sound = soundWhen == null ? pool[number].alarmMode : Choice("soundWhen", soundWhen, Alarms);
            var warning = warnWhen == null ? pool[number].systemWarningMode : Choice("warnWhen", warnWhen, Alarms);
            var filter = item == null ? pool[number].cargoFilter : item.Length == 0 ? 0 : Here.Item(item).ID;
            var icon = warnIcon == null ? pool[number].systemWarningSignalId : Sign(warnIcon);
            var making = spawn == null ? pool[number].spawnItemOperator : Choice("spawn", spawn, "off", "make items", "destroy items");
            if (spawn != null && !GameMain.sandboxToolsEnabled)
            {
                throw new ToolException("A monitor makes and destroys items only in sandbox mode");
            }
            pool[number].SetPeriodTickCount((int)Math.Round(period * Ticks));
            pool[number].SetTargetCargoBytes((int)Math.Round(expected * BytesPerItem));
            pool[number].SetPassOperator((byte)comparison);
            pool[number].SetMonitorMode((byte)sound);
            pool[number].SetSystemWarningMode(warning);
            pool[number].SetSystemWarningSignalId(icon);
            pool[number].SetCargoFilter(filter);
            pool[number].SetSpawnOperator((byte)making);
            var monitor = pool[number];
            return new
            {
                id,
                seconds = monitor.curPeriodTickCount / (double)Ticks,
                items = monitor.targetCargoBytes / (double)BytesPerItem,
                passesWhen = Comparisons[monitor.passOperator],
                item = monitor.cargoFilter > 0 ? Here.ItemName(monitor.cargoFilter) : null,
                counted = monitor.cargoFlow / (double)BytesPerItem,
                state = monitor.GetLogicState().ToString(),
                soundWhen = Alarms[monitor.alarmMode],
                warnWhen = Alarms[monitor.systemWarningMode],
                spawn = monitor.spawnItemOperator == 0 ? null : monitor.spawnItemOperator == 1 ? "make items" : "destroy items",
            };
        }

        [LiveTool("speaker", "Sets the sound of a traffic monitor or another building with a speaker. What is left out stays.")]
        public static object Speaker(
            [Arg("The building's id, from buildings")] int id,
            [Arg("The sound's number, from 1; 0 for none. A new one brings its own pitch, length and repeat")] int? tone = null,
            [Arg("Its pitch, 1 to 109")] int? pitch = null,
            [Arg("Its volume, 0 to 100")] int? volume = null,
            [Arg("How long it sounds, in seconds")] double? length = null,
            [Arg("True sounds again and again")] bool? repeat = null,
            [Arg("Within how many metres it is at its loudest")] double? fullWithin = null,
            [Arg("From how many metres on it isn't heard, at most 400")] double? silentFrom = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var pool = factory.digitalSystem.speakerPool;
            var number = Part(factory, id, e => e.speakerId, "a building with a speaker");
            if (tone is int sound)
            {
                if (sound != 0 && LDB.MIDIs.Select(sound) == null)
                {
                    throw new ToolException($"There is no sound {sound}");
                }
                pool[number].SetTone(sound);
            }
            if (pitch is int key)
            {
                pool[number].SetPitch(key);
            }
            if (volume is int loud)
            {
                pool[number].SetVolume(loud);
            }
            if (length is double seconds)
            {
                pool[number].SetLength((float)seconds);
            }
            if (repeat is bool again)
            {
                pool[number].SetRepeat(again);
            }
            if (fullWithin != null || silentFrom != null)
            {
                pool[number].SetFalloffRadius((float)(fullWithin ?? pool[number].falloffRadius0), (float)(silentFrom ?? pool[number].falloffRadius1));
                if (factory.planet.audio != null)
                {
                    factory.planet.audio.ChangeAudioDataFalloff(pool[number].audioId, pool[number].falloffRadius0, pool[number].falloffRadius1);
                }
            }
            var speaker = pool[number];
            return new { id, tone = (int)speaker.tone, pitch = (int)speaker.pitch, volume = (int)speaker.volume, speaker.length, speaker.repeat, fullWithin = speaker.falloffRadius0, silentFrom = speaker.falloffRadius1 };
        }

        /// <summary>The number of a sign: an item has its own, the game's other signs go by number.</summary>
        internal static int Sign(string icon)
        {
            if (icon.Length == 0)
            {
                return 0;
            }
            if (int.TryParse(icon, out var number))
            {
                return LDB.signals.IconTag(number) != null ? number : throw new ToolException($"There is no sign {number}");
            }
            return LDB.signals.dataArray.FirstOrDefault(s => string.Equals(s.name, icon, StringComparison.OrdinalIgnoreCase))?.ID ?? Here.Item(icon).ID;
        }

        /// <summary>The place of a word in the words it may be.</summary>
        internal static int Choice(string what, string word, params string[] words)
        {
            var at = Array.FindIndex(words, w => string.Equals(w, word, StringComparison.OrdinalIgnoreCase));
            return at >= 0 ? at : throw new ToolException($"{what} is one of {string.Join(", ", words)}, not {word}");
        }

        /// <summary>The number of a building's part, or a refusal when it has none.</summary>
        internal static int Part(PlanetFactory factory, int id, Func<EntityData, int> part, string what)
        {
            BuildingTools.CheckEntity(factory, id);
            var number = part(factory.entityPool[id]);
            return number > 0 ? number : throw new ToolException($"{Here.ItemName(factory.entityPool[id].protoId)} {id} isn't {what}");
        }

        private static int BeltAt(SplitterComponent splitter, int side)
        {
            return side switch
            {
                0 => splitter.beltA,
                1 => splitter.beltB,
                2 => splitter.beltC,
                _ => splitter.beltD,
            };
        }

        private static bool IsOut(SplitterComponent splitter, int belt)
        {
            return belt == splitter.output0 || belt == splitter.output1 || belt == splitter.output2 || belt == splitter.output3;
        }

        /// <summary>The place in a building where an item goes that it uses up.</summary>
        private static MachineSlot Slot(PlanetFactory factory, int id, ItemProto item)
        {
            BuildingTools.CheckEntity(factory, id);
            var entity = factory.entityPool[id];
            var generators = factory.powerSystem.genPool;
            if (entity.powerGenId > 0)
            {
                var number = entity.powerGenId;
                if (Takes(ItemProto.fuelNeeds, generators[number].fuelMask, item.ID))
                {
                    return new MachineSlot(
                        id,
                        MostInMachine,
                        () => (generators[number].fuelId, generators[number].fuelCount, generators[number].fuelInc),
                        (i, count, inc) =>
                        {
                            if (count == 0)
                            {
                                generators[number].ClearFuel();
                            }
                            else
                            {
                                generators[number].SetNewFuel(i, (short)count, (short)inc);
                            }
                        });
                }
                if (Takes(ItemProto.catalystNeeds, generators[number].catalystMask, item.ID))
                {
                    if (!Here.Data.history.useIonLayer)
                    {
                        throw new ToolException("Ray receivers take graviton lenses once the technology for it is researched");
                    }
                    return new MachineSlot(
                        id,
                        MostInMachine,
                        () => (generators[number].catalystId, generators[number].catalystCount, generators[number].catalystInc),
                        (i, count, inc) =>
                        {
                            if (count == 0)
                            {
                                generators[number].ClearCatalyst();
                            }
                            else
                            {
                                generators[number].SetNewCatalyst(i, (short)count, (short)inc);
                            }
                        });
                }
            }
            if (entity.turretId > 0)
            {
                var turrets = factory.defenseSystem.turrets.buffer;
                var number = entity.turretId;
                if (Takes(ItemProto.turretNeeds, (int)turrets[number].ammoType, item.ID))
                {
                    return new MachineSlot(
                        id,
                        MostInMachine,
                        () => (turrets[number].itemId, turrets[number].itemCount, turrets[number].itemInc),
                        (i, count, inc) =>
                        {
                            if (count == 0 || (turrets[number].itemId != i && turrets[number].itemId != 0))
                            {
                                turrets[number].ClearItem();
                            }
                            if (count > 0)
                            {
                                turrets[number].SetNewItem(i, (short)count, (short)inc);
                            }
                        });
                }
            }
            if (entity.powerExcId > 0)
            {
                var pool = factory.powerSystem.excPool;
                var number = entity.powerExcId;
                if (item.ID == pool[number].emptyId)
                {
                    return new MachineSlot(id, MostAccumulators, () => (item.ID, pool[number].emptyCount, pool[number].emptyInc), (_, count, inc) => pool[number].SetEmptyCount(count, inc));
                }
                if (item.ID == pool[number].fullId)
                {
                    return new MachineSlot(id, MostAccumulators, () => (item.ID, pool[number].fullCount, pool[number].fullInc), (_, count, inc) => pool[number].SetFullCount(count, inc));
                }
            }
            throw new ToolException($"{Here.ItemName(entity.protoId)} {id} doesn't use up {item.name}");
        }

        private static bool Takes(int[][] needs, int kind, int item)
        {
            return kind > 0 && kind < needs.Length && needs[kind]?.Contains(item) == true;
        }

        /// <summary>One place in a building: what lies in it, and how it is written.</summary>
        private sealed class MachineSlot
        {
            private readonly Func<(int Item, int Count, int Inc)> _read;
            private readonly Action<int, int, int> _write;

            public MachineSlot(int id, int most, Func<(int Item, int Count, int Inc)> read, Action<int, int, int> write)
            {
                Id = id;
                Most = most;
                _read = read;
                _write = write;
            }

            public int Id { get; }

            public int Most { get; }

            public bool Holds(int item)
            {
                var (there, have, _) = _read();
                return there == item && have > 0;
            }

            /// <summary>Brings it to that many of the item, and says how many lie in it then.</summary>
            public int Fill(int item, int count)
            {
                var (there, have, points) = _read();
                if (there != item && have > 0)
                {
                    if (count == 0)
                    {
                        return 0;
                    }
                    var fresh = Exchange.Take(item, count, out var freshPoints);
                    if (fresh > 0)
                    {
                        Here.Player.TryAddItemToPackage(there, have, points, true);
                        _write(item, fresh, freshPoints);
                    }
                    return fresh;
                }
                if (count > have)
                {
                    var added = Exchange.Take(item, count - have, out var inc);
                    if (added == 0)
                    {
                        // Writing would clear what a turret has in its chamber.
                        return have;
                    }
                    have += added;
                    points += inc;
                }
                else if (count < have)
                {
                    var over = have - count;
                    var share = points * over / have;
                    var given = Exchange.Give(item, over, share);
                    points -= over == 0 ? 0 : share * given / over;
                    have -= given;
                }
                _write(item, have, points);
                return have;
            }
        }
    }
}
