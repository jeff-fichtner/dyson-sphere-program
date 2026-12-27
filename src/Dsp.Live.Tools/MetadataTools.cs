using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>What metadata buys: research, matrices, a truce with the Dark Fog, and a change of its temper.</summary>
    public static class MetadataTools
    {
        private const int WhiteMatrix = 6006;
        private const int WhiteIndex = 5;

        [LiveTool("metadata", "What metadata the player's account has. It is earned by all saves together.")]
        public static object Show()
        {
            var seed = Here.Data.GetClusterSeedKey();
            return new
            {
                has = Metadata.Has(),
                usableHere = PropertySystem.matrixIds.ToDictionary(Here.ItemName, id => DSPGame.propertySystem.GetItemAvaliableProperty(seed, id)),
                bansAchievements = Here.Data.history.hasUsedPropertyBanAchievement,
            };
        }

        [LiveTool("buy_research", "Completes research with metadata, as the button in the tree does. It spends the player's account's metadata and ends achievements for this save.")]
        public static object BuyResearch(
            [Arg("The research, by name or id")] string name,
            [Arg("Must be true to spend metadata and give up achievements in this save")] bool spendMetadata = false)
        {
            const int First = 1;
            var history = Here.Data.history;
            var tech = Here.Tech(name);
            if (tech.ID == First || tech.IsHiddenTech || tech.IsObsolete)
            {
                throw new ToolException($"{tech.name} can't be bought");
            }
            if (history.TechUnlocked(tech.ID))
            {
                throw new ToolException($"{tech.name} is done already");
            }
            if (!history.HasPreTechUnlocked(tech.ID))
            {
                throw new ToolException($"{tech.name} needs other research first");
            }
            if (!history.CheckPropertyAdequateForBuyout(tech.ID))
            {
                throw new ToolException($"There isn't enough metadata for {tech.name}");
            }
            if (!spendMetadata)
            {
                throw new ToolException($"{tech.name} would spend metadata from the player's account and end achievements in this save. Call it again with spendMetadata true to pay");
            }
            return new { bought = history.BuyoutTech(tech.ID), research = ResearchTools.Progress(history, tech.ID) };
        }

        [LiveTool("metadata_to_items", "Turns metadata into matrices in the inventory, or white metadata into all kinds. It spends the player's account's metadata and ends achievements for this save.")]
        public static object ToItems(
            [Arg("The matrix, by name or id; empty turns white metadata into one of each other kind")] string item,
            [Arg("How many")] int count,
            [Arg("Must be true to spend metadata and give up achievements in this save")] bool spendMetadata = false)
        {
            var seed = Here.Data.GetClusterSeedKey();
            var id = item.Length == 0 ? WhiteMatrix : Here.Item(item).ID;
            var kind = Array.IndexOf(PropertySystem.matrixIds, id);
            if (kind < 0)
            {
                throw new ToolException($"{Here.ItemName(id)} isn't a matrix");
            }
            Exchange.Within("count", count, 1, int.MaxValue);
            var cost = new int[PropertySystem.matrixIds.Length];
            cost[kind] = count;
            Metadata.Check(cost, 1, spendMetadata, DSPGame.propertySystem.GetItemAvaliableProperty);
            var bought = item.Length == 0 ? PropertySystem.matrixIds.Where(i => i != WhiteMatrix).ToList() : new List<int> { id };
            var had = bought.ToDictionary(i => i, Carried);
            if (item.Length == 0)
            {
                DSPGame.propertySystem.Realize6006AsVariousMatrixToInventory(seed, count);
            }
            else
            {
                DSPGame.propertySystem.RealizePropertyToInventory(seed, id, count);
            }
            return new
            {
                carried = PropertySystem.matrixIds.ToDictionary(Here.ItemName, Carried),
                noRoomSoDropped = Here.Count(bought.Select(i => (i, had[i] + count - Carried(i)))),
            };
        }

        /// <summary>The game puts what doesn't fit into the inventory into the logistics slots, and drops the rest.</summary>
        private static int Carried(int item)
        {
            var player = Here.Player;
            return player.package.GetItemCount(item) + (player.deliveryPackage.unlocked ? player.deliveryPackage.GetItemCount(item) : 0);
        }

        [LiveTool("dark_fog_truce", "Buys a truce with the Dark Fog, or ends one. The game sells it at the communicator near the first star; it spends the player's account's metadata.")]
        public static object Truce(
            [Arg("The matrix whose metadata pays, by name or id; later kinds buy more time")] string pay = "",
            [Arg("How much of it, in steps of 6, at most 600")] int count = 0,
            [Arg("True ends the truce at once")] bool end = false,
            [Arg("Must be true to spend metadata")] bool spendMetadata = false)
        {
            const int Step = 6;
            const int Most = 600;
            const double TicksPerMinute = 3600;
            var history = Here.Data.history;
            if (end)
            {
                AtCommunicator();
                history.dfTruceTimer = 0;
            }
            else if (count > 0)
            {
                AtCommunicator();
                if (history.combatSettings.aggressiveLevel <= EAggressiveLevel.Passive)
                {
                    throw new ToolException("The Dark Fog doesn't attack in this game, so there is nothing to agree on");
                }
                Exchange.Within("count", count, Step, Most);
                if (count % Step != 0)
                {
                    throw new ToolException($"count goes in steps of {Step}, not {count}");
                }
                var kind = Array.IndexOf(PropertySystem.matrixIds, Here.Item(pay).ID);
                if (kind < 0)
                {
                    throw new ToolException($"{pay} isn't a matrix");
                }
                int[] minutes = { 1, 2, 5, 15, 30, 60 };
                var difficulty = history.combatSettings.aggressiveLevel switch
                {
                    EAggressiveLevel.Torpid => 0.5f,
                    EAggressiveLevel.Sharp => 1.5f,
                    EAggressiveLevel.Rampage => 2f,
                    _ => 1f,
                };
                Pay(kind, count, spendMetadata);
                var isNew = history.dfTruceTimer <= 0;
                history.AddTruceTime((long)(count / Step * minutes[kind] * TicksPerMinute / difficulty));
                var doodads = GameMain.gameScenario?.doodadManager;
                if (isNew && doodads != null)
                {
                    doodads.TryCollectDecoration(doodads.dfCommunicator, true);
                }
            }
            return new { minutesLeft = Math.Round(history.dfTruceTimer / TicksPerMinute, 1), aggressiveness = history.combatSettings.aggressiveLevel.ToString() };
        }

        [LiveTool("dark_fog_aggressiveness", "Makes the Dark Fog of this save one step more or less aggressive, for white metadata of the player's account. The game sells it at the communicator near the first star.")]
        public static object Aggressiveness(
            [Arg("more or less")] string change,
            [Arg("Must be true to spend metadata")] bool spendMetadata = false)
        {
            // By the level it has now, from Dummy to Rampage.
            int[] raise = { 15, 15, 30, 60, 60, 0 };
            int[] lower = { 0, 60, 120, 180, 180, 180 };
            var isMore = MachineTools.Choice("change", change, "less", "more") == 1;
            var history = Here.Data.history;
            AtCommunicator();
            var level = history.combatSettings.aggressiveLevel;
            if (level == (isMore ? EAggressiveLevel.Rampage : EAggressiveLevel.Dummy))
            {
                throw new ToolException($"The Dark Fog is at {level} already");
            }
            var step = level switch
            {
                EAggressiveLevel.Dummy => 0,
                EAggressiveLevel.Passive => 1,
                EAggressiveLevel.Torpid => 2,
                EAggressiveLevel.Normal => 3,
                EAggressiveLevel.Sharp => 4,
                _ => 5,
            };
            var cost = Here.Data.gameDesc.isSandboxMode ? 0 : isMore ? raise[step] : lower[step];
            if (cost > 0)
            {
                Metadata.Check(Counts(WhiteIndex, cost), 1, spendMetadata, (_, id) => DSPGame.propertySystem.GetItemTotalProperty(id));
            }
            if (isMore)
            {
                history.IncreaseDFAggressiveness(WhiteMatrix, cost);
            }
            else
            {
                history.DecreaseDFAggressiveness(WhiteMatrix, cost);
            }
            return new { was = level.ToString(), aggressiveness = history.combatSettings.aggressiveLevel.ToString(), paid = cost };
        }

        /// <summary>The game opens this window only near the Dark Fog's communicator.</summary>
        private static void AtCommunicator()
        {
            const double Reach = 500;
            var data = Here.Data;
            if (!data.gameDesc.isCombatMode)
            {
                throw new ToolException("This game has no Dark Fog");
            }
            var communicator = GameMain.gameScenario?.doodadManager?.dfCommunicator;
            if (communicator == null || communicator.protoId == 0 || data.localStar?.id != data.galaxy.birthStarId || (communicator.uPosition - data.mainPlayer.uPosition).magnitude > Reach)
            {
                throw new ToolException($"The mecha must be within {Reach} metres of the Dark Fog's communicator, in space near the first star; fly_to flies there");
            }
        }

        private static void Pay(int kind, int count, bool spend)
        {
            if (Here.Data.gameDesc.isSandboxMode)
            {
                return;
            }
            Metadata.Check(Counts(kind, count), 1, spend, (_, id) => DSPGame.propertySystem.GetItemTotalProperty(id));
            var item = PropertySystem.matrixIds[kind];
            DSPGame.propertySystem.AddItemConsumption(Here.Data.GetClusterSeedKey(), item, count);
            Here.Data.history.AddPropertyItemConsumption(item, count, false);
        }

        private static int[] Counts(int kind, int count)
        {
            var counts = new int[PropertySystem.matrixIds.Length];
            counts[kind] = count;
            return counts;
        }
    }
}
