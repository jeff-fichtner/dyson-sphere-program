using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Metadata, the game's name for what a player's saves earn together. It belongs to the account: what one save spends,
    /// every other one is without, so nothing here spends it without being told to.
    /// </summary>
    internal static class Metadata
    {
        /// <summary>Counts by kind, times a factor, under the matrices' names.</summary>
        public static Dictionary<string, int> Named(int[] counts, int times)
        {
            return counts
                .Select((count, i) => (Count: count, Item: PropertySystem.matrixIds[i]))
                .Where(c => c.Count > 0)
                .ToDictionary(c => Here.ItemName(c.Item), c => c.Count * times);
        }

        /// <summary>What the account has of each kind.</summary>
        public static Dictionary<string, long> Has()
        {
            return PropertySystem.matrixIds.ToDictionary(Here.ItemName, DSPGame.propertySystem.GetItemTotalProperty);
        }

        /// <summary>Refuses to go on when the account has too little or nobody said to spend it.</summary>
        public static void Check(int[] counts, int times, bool spend, Func<long, int, long> available)
        {
            var seed = Here.Data.GetClusterSeedKey();
            var cost = string.Join(", ", Named(counts, times).Select(c => $"{c.Value} {c.Key}"));
            for (var i = 0; i < counts.Length; i++)
            {
                if (available(seed, PropertySystem.matrixIds[i]) < (long)counts[i] * times)
                {
                    throw new ToolException($"This costs {cost} of metadata, and there isn't enough");
                }
            }
            if (!spend)
            {
                throw new ToolException($"This costs {cost} of metadata, from the player's account, for all saves. Call it again with spendMetadata true to pay");
            }
        }
    }
}
