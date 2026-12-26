using System.Collections.Generic;
using System.Linq;
using Dsp.Guide;

namespace Dsp.Guide.Mod;

/// <summary>The game's own tables of items, recipes and research, in the player's language.</summary>
internal static class GameBook
{
    public static Book Read()
    {
        var book = new Book();
        foreach (var item in LDB.items.dataArray)
        {
            book.Items[item.ID] = new BookItem
            {
                Id = item.ID,
                Name = item.name,
                Mined = item.Type == EItemType.Resource,
                Heat = item.FuelType == 0 ? 0 : item.HeatValue / 1e6,
                Machine = Machine(item.prefabDesc),
            };
        }
        foreach (var recipe in LDB.recipes.dataArray)
        {
            book.Recipes[recipe.ID] = new BookRecipe
            {
                Id = recipe.ID,
                Name = recipe.name,
                Kind = recipe.Type.ToString(),
                Seconds = recipe.TimeSpend / 60.0,
                Alternative = recipe.Explicit,
                ByHand = recipe.Handcraft,
                In = Amounts(recipe.Items, recipe.ItemCounts),
                Out = Amounts(recipe.Results, recipe.ResultCounts),
            };
        }
        foreach (var tech in LDB.techs.dataArray)
        {
            book.Techs[tech.ID] = new BookTech
            {
                Id = tech.ID,
                Name = tech.name,
                Before = tech.PreTechs.Concat(tech.PreTechsImplicit).Where(t => t > 0).ToList(),
                Set = Amounts(tech.Items, tech.ItemPoints),
                Hash = tech.HashNeeded,
                InLabs = tech.IsLabTech,
                Opens = tech.UnlockRecipes.ToList(),
            };
        }
        return book;
    }

    private static List<Amount> Amounts(int[] items, int[] counts)
    {
        return items.Select((item, i) => new Amount { Item = item, Count = counts[i] }).ToList();
    }

    private static BookMachine? Machine(PrefabDesc? building)
    {
        if (building == null)
        {
            return null;
        }
        return new BookMachine
        {
            Speed = building.isAssembler ? building.assemblerSpeed / 10000.0 : building.isLab ? building.labAssembleSpeed / 10000.0 : 0,
            Takes = GameReader.Megawatts(building.workEnergyPerTick),
            Gives = building.isPowerGen ? GameReader.Megawatts(building.genEnergyPerTick) : 0,
            Burns = building.isPowerGen ? GameReader.Megawatts(building.useFuelPerTick) : 0,
            Range = building.isTurret ? building.turretMaxAttackRange : 0,
            Wind = building.windForcedPower,
            Solar = building.photovoltaic,
        };
    }
}
