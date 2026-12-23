using Dsp.Core.Game;

namespace Dsp.Extract;

public sealed partial class SaveEditor
{
    /// <summary>How the game numbers what a station slot does.</summary>
    internal static readonly string[] SlotRoles = ["storage", "supply", "demand"];

    /// <summary>A belt port of a station that lets items out.</summary>
    private const int PortOut = 1;

    /// <summary>
    /// How far from a planet's centre the player is put. The save doesn't hold how high the ground is;
    /// this is above the highest ground of a planet one can walk on, and the player drops to it.
    /// </summary>
    private const double DropRadius = 220;

    /// <summary>Everything on a planet one can walk on is nearer its centre than this; a gas giant's collectors are far outside.</summary>
    private const double WalkableRadius = 300;

    private void SetVeins(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        var planet = Need(edit.Planet, "planet", edit.Kind);
        var number = Need(edit.VeinGroup, "vein group", edit.Kind);
        var amount = Need(edit.Amount, "amount", edit.Kind);
        var group = copy.Part<VeinsPart>(SavePartKind.Veins, planet).Records
            .Where(v => v.Id != 0 && v.Group == number)
            .ToList();
        if (group.Count == 0)
        {
            throw new KeyNotFoundException($"Planet {planet} has no vein group {number}; inspect_save lists them");
        }
        if (amount < group.Count || amount > (long)group.Count * int.MaxValue)
        {
            throw new ArgumentException($"Vein group {number} has {group.Count} veins, so it can hold from {group.Count} (a vein with nothing is gone from the game) to {(long)group.Count * int.MaxValue}, not {amount}");
        }
        var old = group.Sum(v => (long)v.Amount);
        // Each vein keeps its share of the group, with 1 at least; what rounding leaves over goes to the first with room.
        var left = amount - group.Count;
        var spare = left;
        foreach (var vein in group)
        {
            var share = (long)(left * ((double)vein.Amount / old));
            share = Math.Min(Math.Min(share, spare), int.MaxValue - 1);
            vein.Amount = (int)share + 1;
            spare -= share;
        }
        foreach (var vein in group)
        {
            var more = (int)Math.Min(spare, int.MaxValue - vein.Amount);
            vein.Amount += more;
            spare -= more;
        }
        changes.Add(new SaveChange($"planet {planet}", $"vein group {number} ({data.ItemName(group[0].Product)})", old, amount));
    }

    private static void MovePlayer(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        var planet = Need(edit.Planet, "planet", edit.Kind);
        var latitude = Need(edit.Latitude, "latitude", edit.Kind);
        var longitude = Need(edit.Longitude, "longitude", edit.Kind);
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
        {
            throw new ArgumentException($"{latitude}, {longitude} is no place on a planet: latitude goes from -90 to 90 and longitude from -180 to 180");
        }
        var entities = copy.Part<EntitiesPart>(SavePartKind.Entities, planet);
        var veins = copy.Part<VeinsPart>(SavePartKind.Veins, planet);
        var known = entities.Entities.Where(e => e.Id != 0).Select(e => e.Position)
            .Concat(veins.Records.Where(v => v.Id != 0).Select(v => v.Position));
        if (!known.Any(p => Place.Radius(p) < WalkableRadius))
        {
            throw new InvalidOperationException($"Nothing in the save shows that planet {planet} can be walked on (a gas giant can't), so the player isn't put there");
        }
        var place = copy.Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        if (place.Version >= 4 && !place.Alive)
        {
            throw new InvalidOperationException("The player is dead in this save; the game has to bring them back first");
        }
        var mecha = copy.Part<MechaPart>(SavePartKind.Mecha);
        if (place.Planet != planet && mecha.DronesIdle != mecha.DronesAlive)
        {
            throw new InvalidOperationException($"{mecha.DronesAlive - mecha.DronesIdle} construction drones are at work on planet {place.Planet}; save again once they are back, then move the player");
        }
        changes.Add(new SaveChange("player", "planet", place.Planet, planet));
        changes.Add(new SaveChange("player", "place", place.Planet == 0 ? "in space" : Place.Describe(place.Position), Place.Describe(Place.At(latitude, longitude, DropRadius))));
        place.LocalPlanet = planet;
        place.Planet = planet;
        place.Position = Place.At(latitude, longitude, DropRadius);
        // Walking, not warping and not moving in space: the game works out the place in space from the planet.
        place.Movement = 0;
        place.WarpState = 0;
        place.WarpCommand = false;
        Array.Clear(place.SpeedInSpace);
    }

    private void SetBuilding(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        var planet = Need(edit.Planet, "planet", edit.Kind);
        var building = FindBuilding(copy, planet, Need(edit.BuildingId, "building id", edit.Kind));
        var name = Name(planet, building);
        if (edit.Recipe is null && edit.Researching is null && edit.SpeedUp is null && edit.Filter is null && edit.BlockedSlots is null && edit.Slot is null)
        {
            throw new ArgumentException("A Building edit needs a setting: recipe, researching, speed-up, filter, blocked slots, or a station slot");
        }
        if (edit.Recipe is not null || edit.Researching is not null)
        {
            SetFunction(copy, planet, building, name, edit, changes);
        }
        if (edit.SpeedUp is not null)
        {
            SetSpeedUp(copy, planet, building, name, edit.SpeedUp.Value, changes);
        }
        if (edit.Filter is not null)
        {
            SetFilter(copy, planet, building, name, ItemOrNone(edit.Filter)?.Id ?? 0, changes);
        }
        if (edit.BlockedSlots is not null)
        {
            SetBlockedSlots(copy, planet, building, name, edit.BlockedSlots.Value, changes);
        }
        if (edit.Slot is not null)
        {
            SetStationSlot(copy, planet, building, name, edit, changes);
        }
    }

    private void SetFunction(SaveCopy copy, int planet, Entity building, string name, SaveEdit edit, List<SaveChange> changes)
    {
        if (edit.Recipe is not null && edit.Researching == true)
        {
            throw new ArgumentException("A lab makes a recipe or researches, not both");
        }
        var recipe = edit.Recipe is null || IsNone(edit.Recipe) ? null : data.FindRecipe(edit.Recipe);
        var history = copy.Part<HistoryPart>(SavePartKind.History);
        if (recipe is not null && !history.Recipes.Contains(recipe.Id))
        {
            throw new InvalidOperationException($"{recipe.Name} isn't unlocked in this save{(recipe.UnlockedBy is int tech ? $"; {data.TechsById[tech].Name} unlocks it" : "")}");
        }
        if (building.Component(EntityComponent.Assembler) is > 0 and var machineId)
        {
            if (edit.Researching is not null)
            {
                throw new InvalidOperationException($"{name} is no lab, so it can't research");
            }
            var makes = data.BuildingsByModel[building.Model].Assembler!.RecipeType;
            if (recipe is not null && recipe.Type != makes)
            {
                throw new InvalidOperationException($"{name} runs {makes} recipes, and {recipe.Name} is a {recipe.Type} recipe");
            }
            var machine = copy.Part<AssemblersPart>(SavePartKind.Assemblers, planet).Records[machineId - 1];
            var old = machine.Recipe;
            if (old == (recipe?.Id ?? 0))
            {
                return;
            }
            GiveBack(copy, old, machine.Served, machine.ServedPoints, machine.Produced, machine.Time > 0, name, changes);
            machine.SetRecipe(recipe);
            building.Sign.Show(EntitySign.RecipeIcon, machine.Recipe);
            changes.Add(new SaveChange(name, "recipe", RecipeOrNoneName(old), RecipeOrNoneName(machine.Recipe)));
        }
        else if (building.Component(EntityComponent.Lab) > 0)
        {
            if (recipe is not null && recipe.Type != RecipeType.Research)
            {
                throw new InvalidOperationException($"{name} makes matrices, and {recipe.Name} is a {recipe.Type} recipe");
            }
            foreach (var lab in Stack(copy, planet, building))
            {
                SetLab(copy, planet, lab, recipe, edit.Researching == true, history.CurrentResearch, changes);
            }
        }
        else
        {
            throw new InvalidOperationException($"{name} runs no recipe that can be set");
        }
    }

    private void SetLab(SaveCopy copy, int planet, Entity building, Recipe? recipe, bool research, int currentResearch, List<SaveChange> changes)
    {
        var name = Name(planet, building);
        var lab = copy.Part<LabsPart>(SavePartKind.Labs, planet).Records[building.Component(EntityComponent.Lab) - 1];
        if (lab.Researching == research && lab.Recipe == (recipe?.Id ?? 0))
        {
            return;
        }
        var old = LabDoes(lab);
        if (lab.Makes)
        {
            GiveBack(copy, lab.Recipe, lab.Served, lab.ServedPoints, lab.Produced, lab.Time > 0, name, changes);
        }
        else if (lab.Researching)
        {
            for (var i = 0; i < lab.Matrix.Length; i++)
            {
                // A matrix is held as the points research takes from it; a part of one is lost, as in the game.
                var whole = lab.Matrix[i] / LabRecord.PointsPerMatrix;
                if (whole > 0)
                {
                    Give(copy, LabRecord.Matrices[i], whole, lab.MatrixPoints[i] / LabRecord.PointsPerMatrix, $"back from {name}", changes);
                }
            }
        }
        var inLabs = data.TechsById.TryGetValue(currentResearch, out var tech) && tech.InLabs;
        lab.SetFunction(recipe, research, inLabs ? currentResearch : 0);
        building.Sign.Show(research ? EntitySign.ResearchIcon : EntitySign.RecipeIcon, research ? lab.Research : lab.Recipe);
        changes.Add(new SaveChange(name, "makes", old, LabDoes(lab)));
    }

    private string LabDoes(LabRecord lab)
    {
        return lab.Researching ? "research" : RecipeOrNoneName(lab.Recipe);
    }

    /// <summary>Labs stand on each other and share what they do: the whole stack a lab is in, itself included.</summary>
    private static List<Entity> Stack(SaveCopy copy, int planet, Entity lab)
    {
        var entities = copy.Part<EntitiesPart>(SavePartKind.Entities, planet);
        var stack = new List<Entity> { lab };
        foreach (var slot in new[] { EntitiesPart.BelowSlot, EntitiesPart.AboveSlot })
        {
            for (var at = lab; at.Connections[slot] > 0;)
            {
                at = entities.EntityAt(Connection.Read(at.Connections[slot]).Other)!;
                if (at.Component(EntityComponent.Lab) == 0)
                {
                    break;
                }
                stack.Add(at);
            }
        }
        return stack;
    }

    /// <summary>What the game gives the player when a machine's recipe changes: what it made, what it was fed, and what it was working on.</summary>
    private void GiveBack(SaveCopy copy, int recipeId, int[] served, int[] points, int[] produced, bool working, string name, List<SaveChange> changes)
    {
        if (recipeId == 0)
        {
            return;
        }
        if (!data.RecipesById.TryGetValue(recipeId, out var recipe) || recipe.Inputs.Count != served.Length || recipe.Outputs.Count != produced.Length)
        {
            throw new InvalidOperationException($"{name} runs a recipe the installed game has changed; load the save in the game and save it again first");
        }
        for (var i = 0; i < produced.Length; i++)
        {
            if (produced[i] > 0)
            {
                Give(copy, recipe.Outputs[i].Item, produced[i], points: 0, $"back from {name}", changes);
            }
        }
        for (var i = 0; i < served.Length; i++)
        {
            var count = served[i] + (working ? recipe.Inputs[i].Count : 0);
            if (count > 0)
            {
                Give(copy, recipe.Inputs[i].Item, count, Math.Min(points[i], served[i] * 10), $"back from {name}", changes);
            }
        }
    }

    private void SetSpeedUp(SaveCopy copy, int planet, Entity building, string name, bool speedUp, List<SaveChange> changes)
    {
        void Allow(int recipeId)
        {
            if (!data.RecipesById.TryGetValue(recipeId, out var recipe) || !recipe.ExtraProducts)
            {
                throw new InvalidOperationException($"{name} has no choice there: {(recipeId == 0 ? "it runs no recipe" : $"sprayed inputs only ever speed {data.RecipeName(recipeId)} up")}");
            }
        }

        if (building.Component(EntityComponent.Assembler) is > 0 and var machineId)
        {
            var machine = copy.Part<AssemblersPart>(SavePartKind.Assemblers, planet).Records[machineId - 1];
            Allow(machine.Recipe);
            changes.Add(new SaveChange(name, "sprayed inputs", SprayDoes(machine.SpeedUp), SprayDoes(speedUp)));
            machine.SpeedUp = speedUp;
        }
        else if (building.Component(EntityComponent.Lab) > 0)
        {
            foreach (var entity in Stack(copy, planet, building))
            {
                var lab = copy.Part<LabsPart>(SavePartKind.Labs, planet).Records[entity.Component(EntityComponent.Lab) - 1];
                Allow(lab.Recipe);
                changes.Add(new SaveChange(Name(planet, entity), "sprayed inputs", SprayDoes(lab.SpeedUp), SprayDoes(speedUp)));
                lab.SpeedUp = speedUp;
            }
        }
        else
        {
            throw new InvalidOperationException($"{name} is no machine or lab, so sprayed inputs do nothing in it");
        }
    }

    private static string SprayDoes(bool speedUp)
    {
        return speedUp ? "speed" : "extra products";
    }

    private void SetFilter(SaveCopy copy, int planet, Entity building, string name, int item, List<SaveChange> changes)
    {
        if (building.Component(EntityComponent.Sorter) is > 0 and var sorterId)
        {
            var sorter = copy.Part<SortersPart>(SavePartKind.Sorters, planet).Records[sorterId - 1];
            changes.Add(new SaveChange(name, "filter", ItemOrNoneName(sorter.Filter), ItemOrNoneName(item)));
            sorter.Filter = checked((short)item);
            building.Sign.Show(EntitySign.ItemIcon, item);
        }
        else if (building.Component(EntityComponent.Splitter) is > 0 and var splitterId)
        {
            var splitter = copy.Part<SplittersPart>(SavePartKind.Splitters, planet).Records[splitterId - 1];
            if (!splitter.OutputPriority)
            {
                throw new InvalidOperationException($"{name} has no priority output for a filter to be on; the game sets which output that is");
            }
            changes.Add(new SaveChange(name, "filter", ItemOrNoneName(splitter.Filter), ItemOrNoneName(item)));
            splitter.Filter = item;
        }
        else
        {
            throw new InvalidOperationException($"{name} is no sorter or splitter, so it has no filter that can be set");
        }
    }

    private static void SetBlockedSlots(SaveCopy copy, int planet, Entity building, string name, int blocked, List<SaveChange> changes)
    {
        var boxId = building.Component(EntityComponent.Storage);
        if (boxId == 0)
        {
            throw new InvalidOperationException($"{name} is no storage box, so it has no slots to block");
        }
        var box = copy.Part<StoragesPart>(SavePartKind.Storages, planet).Boxes[boxId - 1]!;
        if (blocked < 0 || blocked > box.Slots.Count)
        {
            throw new ArgumentException($"{name} has {box.Slots.Count} slots, so {blocked} can't be blocked");
        }
        changes.Add(new SaveChange(name, "blocked slots", box.Blocked, blocked));
        box.Blocked = blocked;
    }

    private void SetStationSlot(SaveCopy copy, int planet, Entity building, string name, SaveEdit edit, List<SaveChange> changes)
    {
        var stationId = building.Component(EntityComponent.Station);
        if (stationId == 0)
        {
            throw new InvalidOperationException($"{name} is no station, so it has no item slots to set");
        }
        var station = copy.Part<StationsPart>(SavePartKind.Stations, planet).Stations[stationId - 1]!;
        var number = Need(edit.Slot, "slot", edit.Kind);
        if (number < 1 || number > station.Slots.Count)
        {
            throw new ArgumentException($"{name} has slots 1 to {station.Slots.Count}, not {number}");
        }
        if (station.Collector || station.Miner)
        {
            throw new InvalidOperationException($"{name} gathers what is where it stands, so its slots can't be set");
        }
        var slot = station.Slots[number - 1];
        var old = Describe(slot);
        var item = edit.Item is null ? data.ItemsById.GetValueOrDefault(slot.Item) : ItemOrNone(edit.Item);
        if ((item?.Id ?? 0) != slot.Item)
        {
            ChangeSlotItem(copy, station, slot, number, item, name, changes);
        }
        if (item is null)
        {
            if (edit.Limit is not null || edit.Local is not null || edit.Remote is not null)
            {
                throw new ArgumentException($"Slot {number} of {name} is for no item, so there is nothing else to set on it");
            }
        }
        else
        {
            var most = MostInSlot(copy, building, station);
            var limit = edit.Limit ?? (slot.Limit == 0 ? most : slot.Limit);
            if (limit < 0 || limit > most)
            {
                throw new ArgumentException($"A slot of {name} may hold {most} at most with this save's research, not {limit}");
            }
            slot.Limit = limit;
            slot.Local = edit.Local is null ? slot.Local : Role(edit.Local);
            if (edit.Remote is not null && !station.Interstellar)
            {
                throw new ArgumentException($"{name} serves its planet alone, so its slots do nothing between planets");
            }
            slot.Remote = edit.Remote is null ? slot.Remote : Role(edit.Remote);
        }
        changes.Add(new SaveChange(name, $"slot {number}", old, Describe(slot)));
    }

    private void ChangeSlotItem(SaveCopy copy, StationRecord station, StationSlot slot, int number, Item? item, string name, List<SaveChange> changes)
    {
        if (slot.LocalOrder != 0 || slot.RemoteOrder != 0)
        {
            throw new InvalidOperationException($"Slot {number} of {name} has {data.ItemName(slot.Item)} on its way by drone or ship; its item can't change until that has arrived");
        }
        if (item is not null && station.Slots.Any(s => s.Item == item.Id))
        {
            throw new InvalidOperationException($"{name} has a slot for {item.Name} already");
        }
        if (slot.Count > 0)
        {
            Give(copy, slot.Item, slot.Count, slot.Points, $"back from {name}", changes);
        }
        slot.Clear();
        slot.Item = item?.Id ?? 0;
        if (item is not null)
        {
            return;
        }
        // A belt port that let the item out has nothing to let out now.
        foreach (var port in station.Ports.Where(p => p.Direction == PortOut && p.Slot == number))
        {
            port.LetNothingOut();
        }
    }

    private int MostInSlot(SaveCopy copy, Entity building, StationRecord station)
    {
        var upgrades = copy.Part<HistoryPart>(SavePartKind.History).Upgrades;
        var extra = station.Interstellar ? "remoteStationExtraStorage" : "localStationExtraStorage";
        return data.BuildingsByModel[building.Model].Station!.SlotLimit + (int)(upgrades.Has(extra) ? upgrades[extra] : 0);
    }

    private object? Describe(StationSlot slot)
    {
        return slot.Item == 0
            ? null
            : new { item = data.ItemName(slot.Item), limit = slot.Limit, local = SlotRoles[slot.Local], remote = SlotRoles[slot.Remote] };
    }

    private static int Role(string name)
    {
        var role = Array.IndexOf(SlotRoles, name.Trim().ToLowerInvariant());
        return role >= 0 ? role : throw new ArgumentException($"\"{name}\" is not what a slot does; use supply, demand or storage");
    }
}
